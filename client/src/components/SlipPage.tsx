import { useEffect, useState } from 'react';

/** RMO 24-2023 7.k: printed in bold at the foot of every supplementary document (delivery receipt, deposit slip, transfer slip ...). */
export function NotValidForInputTax({ className = '' }: { className?: string }) {
  return <div className={`mt-2 text-center text-[10px] font-bold uppercase ${className}`}>This document is not valid for claim of input tax.</div>;
}

/** Browsers ignore "size: 80mm auto", so the paper would fall back to the printer's default. This sets 80 mm wide and the slip's own height. */
export function SlipPage() {
  const [height, setHeight] = useState(200);

  useEffect(() => {
    const watch = new MutationObserver(() => fit());
    const fit = () => {
      const slip = document.querySelector('article');
      if (!slip) return;
      // Measure a copy laid out as it prints (72 mm wide, no padding), since the screen preview is padded.
      const copy = slip.cloneNode(true) as HTMLElement;
      copy.style.cssText = 'position:absolute;left:-9999px;top:0;width:72mm;padding:0;margin:0;min-height:0';
      document.body.appendChild(copy);
      const mm = (copy.offsetHeight * 25.4) / 96;
      copy.remove();
      setHeight(Math.ceil(mm) + 10);
      watch.takeRecords(); // drop the mutations made by the measuring copy
    };
    fit();
    watch.observe(document.body, { childList: true, subtree: true });
    return () => watch.disconnect();
  }, []);

  return <style>{`@page { size: 80mm ${height}mm; margin: 4mm; }`}</style>;
}
