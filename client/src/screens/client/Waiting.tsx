import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useOnline } from '../../hooks';
import { useAuth } from '../../state/auth';
import { useWishlist } from '../../state/wishlist';
import { BrandMark, Icon } from '../../components/ui';
import { PinPad } from '../../components/PinPad';

const RETRY_MS = 5000;

/** The client waits here; any associate at this branch takes the tablet back with their PIN. */
export function Waiting() {
  const navigate = useNavigate();
  const online = useOnline();
  const { exitClientMode, error, lockedForSeconds } = useAuth();
  // A PIN entered without a connection is kept and re-sent until the server answers.
  const [pending, setPending] = useState<string | null>(null);

  // R13: reached without tapping Done (the staff icon), so an unsaved list goes to the server
  // anonymously and the associate sees it as "From client: n items". Done already saved and
  // cleared it. The ref keeps StrictMode's second effect run from saving it twice.
  const { lines, save } = useWishlist();
  const handedBack = useRef(false);
  useEffect(() => {
    if (handedBack.current) return;
    handedBack.current = true;
    if (lines.length > 0) void save();
  }, [lines, save]);

  const attempt = useCallback(
    async (pin: string) => {
      const ok = await exitClientMode(pin);
      if (ok) navigate('/catalog', { replace: true });
      else setPending(navigator.onLine ? null : pin);
      return ok;
    },
    [exitClientMode, navigate],
  );

  useEffect(() => {
    if (!pending) return;
    const timer = window.setInterval(() => void attempt(pending), RETRY_MS);
    return () => window.clearInterval(timer);
  }, [pending, attempt]);

  const offline = !online || pending !== null;

  return (
    <div className="flex h-full flex-col items-center justify-center gap-6 bg-surface px-6">
      <BrandMark />
      <div className="text-center">
        <h1 className="font-serif text-[32px] text-on-surface">An associate will be with you shortly</h1>
        <p className="mt-1 text-[15px] text-outline">Associates: enter your PIN to take the tablet back.</p>
      </div>

      {offline && (
        <div className="flex items-center gap-2 rounded-full bg-amber-tint px-4 py-2 text-[14px] font-semibold text-amber-warn" role="status">
          <Icon name="wifi_off" className="text-[18px]" />
          No connection, retrying…
        </div>
      )}

      <div className="rounded-3xl border border-outline-variant/80 bg-white px-10 pt-7 pb-8 shadow-sheet">
        {/* Only the server's PIN verdict is shown, never a network or HTTP error. */}
        <PinPad
          onSubmit={attempt}
          error={offline ? null : error && 'That PIN wasn’t recognised. Please try again.'}
          lockedForSeconds={lockedForSeconds}
        />
      </div>

      <Link to="/client" className="flex h-12 items-center gap-2 text-[15px] font-semibold text-brand">
        <Icon name="arrow_back" className="text-[20px]" />
        Back to browsing
      </Link>
    </div>
  );
}
