import { useEffect, useState } from 'react';
import type { FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync, useTransferFeed } from '../hooks';
import { dayAndTime } from '../format';
import { AppHeader } from '../components/AppHeader';
import { ScanButton } from '../components/ScanButton';
import { Banner, EmptyState, Icon, Spinner } from '../components/ui';
import { useAuth } from '../state/auth';
import type { TransferRow, TransferStatus } from '../types';

export const STATUS: Record<TransferStatus, { label: string; tone: string }> = {
  Draft: { label: 'Draft', tone: 'bg-surface-container text-on-surface-variant' },
  Sent: { label: 'Sent', tone: 'bg-brand-tint text-brand' },
  OutForDelivery: { label: 'Out for delivery', tone: 'bg-brand-tint text-brand' },
  Received: { label: 'Received', tone: 'bg-brand text-white' },
  Cancelled: { label: 'Cancelled', tone: 'bg-error/10 text-error' },
};

type Box = 'in' | 'out' | 'all';

/** Stock moving between branches: what is on its way here, what this branch sent, and a scan box for a slip's QR code. */
export function Transfers() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [box, setBox] = useState<Box>(can('transfer.receive') && !can('transfer.send') ? 'in' : 'all');
  const { data, error, loading, refresh } = useAsync<TransferRow[]>(() => api.transfers(box), `transfers:${box}`, { keepPrevious: false });
  const [code, setCode] = useState('');
  const [scanError, setScanError] = useState<string | null>(null);

  useTransferFeed(() => void refresh());
  useEffect(() => {
    const timer = window.setInterval(() => void refresh(), 30000);
    return () => window.clearInterval(timer);
  }, [refresh]);

  const open = async (number: string) => {
    setScanError(null);
    try {
      const found = await api.findTransfer(number.trim());
      navigate(`/transfers/${found.id}`);
    } catch (caught) {
      setScanError(caught instanceof Error && 'status' in caught && (caught as { status: number }).status === 404 ? `No transfer ${number.trim().toUpperCase()} for this branch.` : errorMessage(caught));
    }
  };
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (code.trim()) void open(code);
    setCode('');
  };

  const boxes: { value: Box; label: string }[] = [
    { value: 'all', label: 'All' },
    { value: 'in', label: 'Incoming' },
    { value: 'out', label: 'Outgoing' },
  ];

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[1180px] flex-1 flex-col gap-4 px-6 py-5">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <h1 className="font-serif text-[24px] text-on-surface">Stock transfers</h1>
            <p className="text-[13px] text-outline">Stock moving between branches: sent, out for delivery, received.</p>
          </div>
          {can('transfer.send') && (
            <button type="button" onClick={() => navigate('/transfers/new')} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white shadow-action hover:bg-brand-dark">
              <Icon name="add" className="text-[20px]" />
              New transfer
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-3">
          <div className="flex gap-2">
            {boxes.map((b) => (
              <button
                key={b.value}
                type="button"
                aria-pressed={box === b.value}
                onClick={() => setBox(b.value)}
                className={`h-10 rounded-full px-4 text-[13px] ${box === b.value ? 'bg-brand-tint font-semibold text-brand' : 'bg-white text-on-surface-variant hover:bg-surface-container-low'}`}
              >
                {b.label}
              </button>
            ))}
          </div>
          <form onSubmit={submit} className="ml-auto flex w-full items-center gap-2 sm:w-auto">
            <label className="flex h-12 min-w-0 flex-1 items-center gap-2 rounded-xl bg-white px-3 shadow-sm sm:w-[280px] sm:flex-none">
              <Icon name="qr_code_scanner" className="text-[20px] text-outline" />
              <input
                value={code}
                onChange={(e) => setCode(e.target.value)}
                placeholder="Scan the slip's QR or type the number"
                aria-label="Open a transfer by its number"
                className="min-w-0 flex-1 border-0 bg-transparent text-[14px] outline-none placeholder:text-outline"
              />
            </label>
            <ScanButton label="Scan a transfer slip" onSku={(value) => void open(value)} />
          </form>
        </div>

        {scanError && <Banner icon="error" onDismiss={() => setScanError(null)}>{scanError}</Banner>}
        {error && <Banner icon="error">{error}</Banner>}
        {loading && !data && <Spinner label="Loading transfers" />}
        {data && data.length === 0 && <EmptyState icon="local_shipping" title="No transfers here" hint="A transfer to or from this branch appears here." />}

        <div className="flex flex-col gap-2">
          {data?.map((t) => (
            <button
              key={t.id}
              type="button"
              onClick={() => navigate(`/transfers/${t.id}`)}
              className="flex items-center gap-4 rounded-2xl bg-white p-4 text-left shadow-tile hover:bg-surface-container-low"
            >
              <span className="flex h-11 w-11 flex-shrink-0 items-center justify-center rounded-full bg-surface-container-low text-on-surface-variant">
                <Icon name={t.direction === 'out' ? 'north_east' : 'south_west'} className="text-[22px]" />
              </span>
              <span className="min-w-0 flex-1">
                <span className="flex flex-wrap items-center gap-2">
                  <span className="font-serif text-[18px] text-on-surface">{t.number}</span>
                  <span className={`rounded-full px-2.5 py-1 text-[11px] font-semibold ${STATUS[t.status].tone}`}>{STATUS[t.status].label}</span>
                </span>
                <span className="mt-0.5 block truncate text-[13px] text-on-surface-variant">
                  {t.from} → {t.to} • {t.units} unit{t.units === 1 ? '' : 's'} • {dayAndTime(t.sentAt ?? t.createdAt)}
                </span>
              </span>
              <Icon name="chevron_right" className="text-[20px] text-outline" />
            </button>
          ))}
        </div>
      </main>
    </div>
  );
}
