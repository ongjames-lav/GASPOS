import { useEffect } from 'react';
import { createPortal } from 'react-dom';
import type { ReactNode } from 'react';

/**
 * Dimmed backdrop for detail sheets, the order drawer and confirmation states.
 * Escape and a scrim tap both close; the tablet has no browser chrome to fall back on.
 */
export function Overlay({
  children,
  onClose,
  className = 'items-end justify-center',
}: {
  children: ReactNode;
  onClose: () => void;
  className?: string;
}) {
  useEffect(() => {
    const handleKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };

    window.addEventListener('keydown', handleKey);
    return () => window.removeEventListener('keydown', handleKey);
  }, [onClose]);

  // Portalled to <body>: an ancestor with backdrop-filter (the header) would otherwise become
  // the containing block of this fixed layer and clip it to its own height.
  return createPortal(
    <div
      className={`fixed inset-0 z-50 flex bg-on-surface/40 backdrop-blur-sm ${className}`}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) onClose();
      }}
    >
      {children}
    </div>,
    document.body,
  );
}
