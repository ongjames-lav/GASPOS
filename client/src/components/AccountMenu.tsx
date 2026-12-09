import { useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { useNavigate } from 'react-router-dom';
import { api, ApiError, errorMessage } from '../api';
import { useAuth } from '../state/auth';
import { Keypad } from './Keypad';
import { Overlay } from './Overlay';
import { Banner, Icon } from './ui';

export const PIN_LENGTH = 4;

/** Fired after the till opens, closes or moves cash, so the Cashier screen re-reads it. */
export const TILL_CHANGED = 'ilaw:till-changed';

/**
 * The avatar menu: who is signed in, editing their profile, and Sign out (free: leaving is never the risky
 * direction on a tablet handed to clients). The pages and Settings are in the side panel.
 */
export function AccountMenu() {
  const { associate, signOut } = useAuth();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);

  return (
    <div className="relative">
      <button
        type="button"
        onClick={() => setOpen((value) => !value)}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label="Account menu"
        title={associate?.name}
        className="flex h-12 w-12 items-center justify-center rounded-full bg-sign-ink text-sign transition-transform active:scale-90"
      >
        <Icon name="person" className="text-[22px]" filled />
      </button>

      {open && (
        <>
          {createPortal(
            <button type="button" aria-label="Close menu" className="fixed inset-0 z-[39] cursor-default" onClick={() => setOpen(false)} />,
            document.body,
          )}
          <div role="menu" className="absolute right-0 top-full z-50 mt-2 w-[270px] rounded-2xl bg-white p-2 shadow-2xl ring-1 ring-outline-variant/30">
            <div className="px-3 py-2">
              <div className="text-[15px] font-semibold text-on-surface">{associate?.name}</div>
              <div className="text-[12px] text-outline">
                {associate?.role} • {associate?.branchName}
              </div>
            </div>

            <div className="my-1 h-px bg-outline-variant/30" />

            <MenuAction
              icon="manage_accounts"
              label="Edit profile"
              locked={false}
              onClick={() => {
                setOpen(false);
                navigate('/profile');
              }}
            />
            <MenuAction
              icon="logout"
              label="Sign out"
              locked={false}
              onClick={() => {
                setOpen(false);
                void signOut();
              }}
            />
          </div>
        </>
      )}

    </div>
  );
}

function MenuAction({
  icon,
  label,
  onClick,
  locked = true,
}: {
  icon: string;
  label: string;
  onClick: () => void;
  locked?: boolean;
}) {
  return (
    <button
      type="button"
      role="menuitem"
      onClick={onClick}
      className="flex h-12 w-full items-center gap-3 rounded-xl px-3 text-left text-[14px] text-on-surface hover:bg-surface-container-low"
    >
      <Icon name={icon} className="text-[20px] text-on-surface-variant" />
      <span className="flex-1">{label}</span>
      {locked && <Icon name="lock" className="text-[16px] text-outline" />}
    </button>
  );
}

/** What the sign-in screen shows for a bad PIN: the server's own sentence, with attempts left. */
export function pinProblem(error: unknown): string {
  if (error instanceof ApiError) {
    const message = (error.payload as { message?: string } | null)?.message;
    return message ? `${error.message} ${message}` : error.message;
  }
  return errorMessage(error);
}

/** One 4-digit entry checked against the signed-in user's own PIN. */
export function PinGate({ title, onVerified, onCancel }: { title: string; onVerified: () => void; onCancel: () => void }) {
  const { associate } = useAuth();
  const [pin, setPin] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Submitting from an effect, and entering digits functionally, keeps quick taps from being dropped.
  useEffect(() => {
    if (pin.length !== PIN_LENGTH) return;
    setBusy(true);
    api
      .verifyPin(pin)
      .then(onVerified)
      .catch((caught: unknown) => {
        setError(pinProblem(caught));
        setPin('');
        setBusy(false);
      });
  }, [pin]);

  const press = (digit: string) => {
    if (busy) return;
    setError(null);
    setPin((v) => (v.length < PIN_LENGTH ? v + digit : v));
  };

  return (
    <Overlay onClose={onCancel} className="items-center justify-center">
      <div className="flex w-[380px] max-w-[calc(100%-1.5rem)] flex-col items-center gap-4 rounded-2xl bg-white p-6 shadow-2xl">
        <div className="text-center">
          <h2 className="font-serif text-[20px] text-on-surface">{title}</h2>
          <p className="text-[13px] text-outline">{associate?.name}, enter your PIN to continue</p>
        </div>
        {error && (
          <div className="w-full">
            <Banner icon="error">{error}</Banner>
          </div>
        )}
        <div className="flex gap-4" aria-label={`${pin.length} of ${PIN_LENGTH} digits entered`}>
          {Array.from({ length: PIN_LENGTH }, (_, i) => (
            <div key={i} className={`h-4 w-4 rounded-full ${i < pin.length ? 'bg-brand' : 'bg-surface-container-highest'}`} />
          ))}
        </div>
        <Keypad onDigit={press} onBackspace={() => setPin((v) => v.slice(0, -1))} onCancel={onCancel} disabled={busy} />
      </div>
    </Overlay>
  );
}
