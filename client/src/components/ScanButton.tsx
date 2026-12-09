import { useEffect, useRef, useState } from 'react';
import { useAuth } from '../state/auth';
import { Icon } from './ui';
import { useFocusTrap } from './useFocusTrap';

/** What the API's Sku column holds; anything else on a tag (a URL, a long string) is not ours. */
// Real SKUs carry spaces and a few marks ("IA 0136-1.2", "IA 9197-2 500+700", "960×660"); a URL still fails on ":" and "/".
const SKU_PATTERN = /^[A-Za-z0-9][A-Za-z0-9 ._+×-]{0,47}$/;

/** A forgotten scan view must not keep the camera on; the idle timers can't reach it on Room home. */
const AUTO_CLOSE_MS = 2 * 60 * 1000;

/** Product barcodes, for filling a product's barcode field. */
export const RETAIL_BARCODES = ['ean_13', 'ean_8', 'upc_a', 'upc_e', 'code_128', 'code_39', 'qr_code'];

/** Camera button for display-tag QR codes (or other `formats`). Renders nothing where the browser can't decode them. */
export function ScanButton({ onSku, formats = ['qr_code'], label = 'Scan a display tag' }: { onSku: (sku: string) => void; formats?: string[]; label?: string }) {
  const [open, setOpen] = useState(false);

  if (!('BarcodeDetector' in window)) return null;

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label={label}
        title={label}
        className="flex h-12 w-12 flex-shrink-0 items-center justify-center rounded-full text-outline transition-colors hover:bg-surface-container hover:text-on-surface"
      >
        <Icon name="qr_code_scanner" className="text-[24px]" />
      </button>
      {open && (
        <ScanOverlay
          formats={formats}
          label={label}
          onClose={() => setOpen(false)}
          onSku={(sku) => {
            setOpen(false);
            onSku(sku);
          }}
        />
      )}
    </>
  );
}

function ScanOverlay({ formats, label, onClose, onSku }: { formats: string[]; label: string; onClose: () => void; onSku: (sku: string) => void }) {
  const { mode } = useAuth();
  const client = mode === 'client';
  const videoRef = useRef<HTMLVideoElement>(null);
  const dialogRef = useRef<HTMLDivElement>(null);
  useFocusTrap(dialogRef);
  const callbacks = useRef({ onClose, onSku });
  callbacks.current = { onClose, onSku };
  const [message, setMessage] = useState<string | null>(null);
  const [unavailable, setUnavailable] = useState(false);

  useEffect(() => {
    // StrictMode runs this effect twice; the flag makes the first run's loop and stream die with it.
    let cancelled = false;
    let frame = 0;
    let stream: MediaStream | null = null;
    const stop = () => {
      cancelled = true;
      cancelAnimationFrame(frame);
      stream?.getTracks().forEach((track) => track.stop());
      stream = null;
    };

    const autoClose = window.setTimeout(() => callbacks.current.onClose(), AUTO_CLOSE_MS);

    (async () => {
      try {
        const media = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
        if (cancelled) {
          media.getTracks().forEach((track) => track.stop());
          return;
        }
        stream = media;

        const video = videoRef.current!;
        video.srcObject = media;
        video.play().catch(() => {}); // not awaited: it can stay pending until the first frame
        const detector = new BarcodeDetector({ formats });

        const tick = async () => {
          if (cancelled) return;
          try {
            const found = await detector.detect(video);
            const value = found.map((code) => code.rawValue.trim()).find(Boolean);
            if (cancelled) return;
            if (value && SKU_PATTERN.test(value)) {
              stop();
              callbacks.current.onSku(value);
              return;
            }
            if (value) setMessage("That tag isn't recognised.");
          } catch {
            // A frame that can't be read (video not ready) is not worth telling anyone about.
          }
          if (!cancelled) frame = requestAnimationFrame(() => void tick());
        };
        void tick();
      } catch {
        stop();
        setUnavailable(true);
      }
    })();

    return () => {
      window.clearTimeout(autoClose);
      stop();
    };
  }, []);

  useEffect(() => {
    const handleKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') callbacks.current.onClose();
    };
    window.addEventListener('keydown', handleKey);
    return () => window.removeEventListener('keydown', handleKey);
  }, []);

  return (
    <div ref={dialogRef} role="dialog" aria-modal="true" aria-label={label} className="fixed inset-0 z-[60] flex flex-col bg-black">
      <video ref={videoRef} muted playsInline className="absolute inset-0 h-full w-full object-cover" />

      <div className="relative flex items-center justify-between p-4">
        <p className="rounded-full bg-black/60 px-4 py-2 text-[15px] text-white">
          {formats.length === 1 ? 'Point the camera at the QR code on the display tag' : 'Point the camera at the barcode'}
        </p>
        <button
          type="button"
          onClick={onClose}
          aria-label="Close scanner"
          className="flex h-14 min-w-14 items-center justify-center gap-2 rounded-full bg-white px-5 text-[16px] font-semibold text-on-surface shadow-action"
        >
          <Icon name="close" className="text-[24px]" />
          Close
        </button>
      </div>

      <div className="relative flex flex-1 items-center justify-center">
        {!unavailable && <div className="h-64 w-64 rounded-3xl border-4 border-white/80" />}
        {(unavailable || message) && (
          <p role="status" className="absolute bottom-10 max-w-md rounded-2xl bg-black/70 px-5 py-3 text-center text-[16px] text-white">
            {unavailable
              ? client
                ? "The camera isn't available. Ask an associate."
                : 'The camera is not available. Check that camera access is allowed for this site.'
              : message}
          </p>
        )}
      </div>
    </div>
  );
}
