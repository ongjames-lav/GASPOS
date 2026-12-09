import { SystemLogo } from '../components/ui';
import { ChangePassword } from '../components/ChangePassword';
import { useAuth } from '../state/auth';

/** Shown once, right after an account from before passwords existed signs in with its PIN. */
export function SetPassword() {
  const { associate, passwordSet, signOut } = useAuth();

  return (
    <div className="flex h-full flex-col items-center justify-center bg-surface text-on-surface">
      <div className="flex w-[460px] max-w-[94vw] flex-col items-center gap-4 rounded-3xl border border-outline-variant/80 bg-white px-10 py-8 shadow-[0_12px_40px_-12px_rgba(26,28,25,0.08)]">
        <SystemLogo />
        <div className="text-center">
          <h1 className="font-serif text-2xl font-semibold">Choose a password</h1>
          <p className="mt-1 text-[13px] text-outline">
            {associate?.name}, you signed in with your PIN. From now on you sign in as <strong>{associate?.username}</strong> with a password.
          </p>
        </div>
        <ChangePassword firstTime onDone={passwordSet} />
        <button type="button" onClick={() => void signOut()} className="h-10 text-[13px] font-medium text-outline underline underline-offset-2">
          Sign out
        </button>
      </div>
    </div>
  );
}
