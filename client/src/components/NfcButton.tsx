import { useEffect, useRef, useState } from 'react';
import { Overlay } from './Overlay';
import { Icon } from './ui';

/** A tap nobody makes must not keep the NFC radio listening. */
const GIVE_UP_MS = 30_000;

/**
 * Reads a customer's card with the device's own NFC (Chrome on Android, over HTTPS). Renders nothing where the
 * browser cannot: iPhones, iPads, Windows tills and plain-http pages use a USB reader in the scan box instead.
 * <code>look</code> sizes and frames the button to sit beside the field it serves.
 */
export function NfcButton({ onCard, look = 'h-[52px] w-[52px] shadow-sm' }: { onCard: (serial: string) => void; look?: string }) {
  const [open, setOpen] = useState(false);
  if (!('NDEFReader' in window)) return null;

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label="Tap a customer card"
        title="Tap a customer card"
        className={`flex flex-shrink-0 items-center justify-center rounded-xl bg-white text-outline hover:text-on-surface ${look}`}
      >
        <Icon name="contactless" className="text-[24px]" />
      </button>
      {open && (
        <NfcScan
          onClose={() => setOpen(false)}
          onCard={(serial) => {
            setOpen(false);
            onCard(serial);
          }}
        />
      )}
    </>
  );
}

function NfcScan({ onClose, onCard }: { onClose: () => void; onCard: (serial: string) => void }) {
  const callbacks = useRef({ onClose, onCard });
  callbacks.current = { onClose, onCard };
  const [message, setMessage] = useState<string | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    const giveUp = window.setTimeout(() => callbacks.current.onClose(), GIVE_UP_MS);
    const reader = new NDEFReader();
    reader.onreading = (event) => {
      if (!event.serialNumber) return setMessage("That card has no number this tablet can read.");
      controller.abort();
      callbacks.current.onCard(event.serialNumber);
    };
    reader.onreadingerror = () => setMessage("Couldn't read the card. Hold it still against the back.");
    reader.scan({ signal: controller.signal }).catch((caught: unknown) => {
      // StrictMode's first run aborts its own scan; that is not an error to show.
      if (controller.signal.aborted) return;
      setMessage(
        caught instanceof DOMException && caught.name === 'NotAllowedError'
          ? 'Allow NFC for this site in Chrome to read cards.'
          : 'NFC is off or unavailable on this device.',
      );
    });
    return () => {
      window.clearTimeout(giveUp);
      controller.abort();
    };
  }, []);

  return (
    <Overlay onClose={onClose} className="items-center justify-center">
      <div role="dialog" aria-modal="true" aria-label="Tap a customer card" className="flex w-[360px] max-w-[calc(100%-1.5rem)] flex-col items-center gap-4 rounded-[20px] bg-white p-6 text-center shadow-sheet">
        <Icon name="contactless" className="text-[48px] text-brand" />
        <p className="text-[16px] text-on-surface">Hold the card to the back of the device</p>
        {message && (
          <p role="status" className="text-[14px] text-error">
            {message}
          </p>
        )}
        <button type="button" onClick={onClose} className="h-12 w-full rounded-xl bg-surface-container-low text-[14px] font-medium text-on-surface">
          Cancel
        </button>
      </div>
    </Overlay>
  );
}
