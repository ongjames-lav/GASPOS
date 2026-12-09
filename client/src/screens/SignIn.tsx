import { useEffect, useState } from 'react';
import type { FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Banner, Icon, SYSTEM_NAME } from '../components/ui';
import { useAuth } from '../state/auth';
import { useSettings } from '../state/settings';
import { stationHome } from '../components/navMenu';

const field =
  'h-14 w-full rounded-xl border border-outline-variant bg-white px-4 text-[16px] text-on-surface outline-none focus:border-brand disabled:opacity-60';

export function SignIn() {
  const navigate = useNavigate();
  const { associate, can, mode, signIn, error, attemptsRemaining, clearError } = useAuth();
  const { settings } = useSettings();

  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [reveal, setReveal] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (associate) navigate(mode === 'staff' ? stationHome(can) : '/', { replace: true });
  }, [associate, can, mode, navigate]);

  const locked = failed && attemptsRemaining === 0;
  const ready = username.trim() !== '' && password !== '' && !submitting && !locked;

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!ready) return;

    setSubmitting(true);
    const ok = await signIn(username.trim(), password);
    if (!ok) {
      setFailed(true);
      setPassword('');
    }
    setSubmitting(false);
  };

  return (
    <div className="flex min-h-dvh flex-col bg-surface text-on-surface">
      <main className="flex flex-1 flex-col items-center justify-center px-4 py-8">
        <form
          onSubmit={(event) => void submit(event)}
          className="flex w-full max-w-md flex-col items-center rounded-2xl border border-outline-variant/50 bg-white px-6 py-7 shadow-sm sm:px-9"
        >
          <span className="flex size-12 items-center justify-center rounded-xl bg-brand-tint text-brand">
            <Icon name="local_gas_station" className="text-2xl" />
          </span>
          <h1 className="mt-4 text-balance text-center font-[family-name:var(--font-brand)] text-2xl">{SYSTEM_NAME}</h1>

          <div className="mt-4 text-center">
            <h2 className="text-sm font-medium text-outline">Staff sign-in</h2>
          </div>

          {error && (
            <div className="mt-4 w-full">
              <Banner tone="error" icon="error" onDismiss={clearError}>
                {failed && attemptsRemaining !== null ? <strong>Incorrect username or password. </strong> : null}
                {error}
              </Banner>
            </div>
          )}

          <div className="mt-5 flex w-full flex-col gap-4">
            <div className="flex flex-col gap-1.5">
              <label htmlFor="username" className="text-[13px] font-medium text-on-surface">
                Username
              </label>
              <input
                id="username"
                value={username}
                onChange={(event) => {
                  setUsername(event.target.value);
                  clearError();
                  setFailed(false);
                }}
                autoFocus
                autoCapitalize="none"
                autoCorrect="off"
                spellCheck={false}
                autoComplete="username"
                disabled={submitting}
                className={field}
              />
            </div>
            <div className="flex flex-col gap-1.5">
              <label htmlFor="password" className="text-[13px] font-medium text-on-surface">
                Password
              </label>
              <div className="relative">
                <input
                  id="password"
                  type={reveal ? 'text' : 'password'}
                  value={password}
                  onChange={(event) => {
                    setPassword(event.target.value);
                    clearError();
                    setFailed(false);
                  }}
                  autoComplete="current-password"
                  disabled={submitting}
                  className={`${field} pr-14`}
                />
                <button
                  type="button"
                  onClick={() => setReveal(!reveal)}
                  aria-label={reveal ? 'Hide password' : 'Show password'}
                  aria-pressed={reveal}
                  className="absolute top-1/2 right-2 flex h-10 w-10 -translate-y-1/2 items-center justify-center rounded-lg text-outline hover:text-on-surface"
                >
                  <Icon name={reveal ? 'visibility_off' : 'visibility'} className="text-[22px]" />
                </button>
              </div>
            </div>
          </div>

          <button
            type="submit"
            disabled={!ready}
            className="mt-5 h-14 w-full rounded-xl bg-brand text-[16px] font-semibold text-white transition-opacity disabled:opacity-50"
          >
            {submitting ? 'Signing in…' : 'Sign in'}
          </button>

          <div className="mt-5 text-center text-[12px] font-medium text-outline">
            <span>Forgot your password? </span>
            <span className="font-semibold text-on-surface underline underline-offset-2">Ask your manager</span>
          </div>

          <div className="mt-5 w-full border-t border-outline-variant/60 pt-4 text-center text-[12px] text-on-surface-variant">
            Developed by: <strong className="font-semibold text-on-surface">Ichthus Technologies Corporation</strong>
          </div>
        </form>

        <p className="mt-4 text-[12px] text-on-surface-variant">
          {locked ? <span className="font-medium text-error">Terminal locked. Ask your manager.</span> : settings.idleTimeoutMinutes > 0 ? `Locks after ${settings.idleTimeoutMinutes} ${settings.idleTimeoutMinutes === 1 ? 'minute' : 'minutes'} idle.` : 'Does not lock automatically.'}
        </p>
      </main>

      <footer className="border-t border-outline-variant/40 bg-white px-6 py-3 text-center text-xs text-outline">
        © {new Date().getFullYear()} {SYSTEM_NAME}
      </footer>
    </div>
  );
}
