import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync, useTransferFeed } from '../hooks';
import { dayAndTime } from '../format';
import { FormPage, Card } from '../components/FormPage';
import { DialogShell } from '../components/TillDialogs';
import { Banner, Icon, Spinner } from '../components/ui';
import type { TransferDetail, TransferProduct, TransferStatus } from '../types';
import { STATUS } from './Transfers';

interface DraftLine {
  productId: number;
  options: string;
  name: string;
  quantity: number;
}

const fieldClass = 'h-12 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

/** /transfers/new builds a draft; /transfers/:id shows one, with the step its branch can take next. */
export function TransferPage() {
  const { id = '' } = useParams();
  return id === 'new' ? <Builder /> : <Detail id={Number(id)} />;
}

const STEPS: { status: TransferStatus; label: string; at: 'sentAt' | 'dispatchedAt' | 'receivedAt'; by: 'sentBy' | 'dispatchedBy' | 'receivedBy' }[] = [
  { status: 'Sent', label: 'Sent', at: 'sentAt', by: 'sentBy' },
  { status: 'OutForDelivery', label: 'Out for delivery', at: 'dispatchedAt', by: 'dispatchedBy' },
  { status: 'Received', label: 'Received', at: 'receivedAt', by: 'receivedBy' },
];

function Detail({ id }: { id: number }) {
  const navigate = useNavigate();
  const { data, error, loading, refresh } = useAsync<TransferDetail>(() => api.transfer(id), `transfer:${id}`, { keepPrevious: false });
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [receiving, setReceiving] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [reason, setReason] = useState('');
  const [got, setGot] = useState<Record<number, { received: string; reason: string }>>({});

  useTransferFeed(() => void refresh());

  const run = async (work: () => Promise<unknown>) => {
    setBusy(true);
    setProblem(null);
    try {
      await work();
      await refresh();
      return true;
    } catch (caught) {
      setProblem(errorMessage(caught));
      return false;
    } finally {
      setBusy(false);
    }
  };

  useEffect(() => {
    if (!data) return;
    setGot(Object.fromEntries(data.lines.map((l) => [l.id, { received: String(l.sent), reason: '' }])));
  }, [data?.row.status, data?.lines.length]); // eslint-disable-line react-hooks/exhaustive-deps

  if (error) return <FormPage title="Transfer" back="/transfers" backLabel="transfers"><Banner icon="error">{error}</Banner></FormPage>;
  if (loading || !data) return <FormPage title="Transfer" back="/transfers" backLabel="transfers"><Spinner label="Loading the transfer" /></FormPage>;
  const { row } = data;
  const reached = (s: TransferStatus) => (s === 'Sent' ? row.sentAt : s === 'OutForDelivery' ? row.dispatchedAt : row.receivedAt);

  const receive = async () => {
    const ok = await run(() =>
      api.receiveTransfer(id, data.lines.map((l) => ({ lineId: l.id, received: Number(got[l.id]?.received ?? l.sent), reason: got[l.id]?.reason ?? '' }))),
    );
    if (ok) setReceiving(false);
  };

  return (
    <FormPage
      title={row.number}
      back="/transfers"
      backLabel="transfers"
      actions={
        row.status !== 'Draft' && (
          <button type="button" onClick={() => navigate(`/transfer/${id}`)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm hover:bg-surface-container-low">
            <Icon name="print" className="text-[18px]" />
            Slip
          </button>
        )
      }
    >
      {problem && <Banner icon="error" onDismiss={() => setProblem(null)}>{problem}</Banner>}
      <Card>
        <div className="flex flex-wrap items-center gap-2 text-[15px] text-on-surface">
          <span className="font-semibold">{row.from}</span>
          <Icon name="arrow_forward" className="text-[18px] text-outline" />
          <span className="font-semibold">{row.to}</span>
          <span className={`ml-auto rounded-full px-3 py-1 text-[12px] font-semibold ${STATUS[row.status].tone}`}>{STATUS[row.status].label}</span>
        </div>

        {row.status === 'Cancelled' ? (
          <p className="text-[14px] text-on-surface-variant">Cancelled{data.cancelReason ? `: ${data.cancelReason}` : ''}.</p>
        ) : (
          <ol className="grid grid-cols-1 gap-2 sm:grid-cols-3">
            {STEPS.map((step) => {
              const at = reached(step.status);
              return (
                <li key={step.status} className={`flex items-center gap-3 rounded-xl p-3 ${at ? 'bg-brand-tint' : 'bg-surface-container-low'}`}>
                  <Icon name={at ? 'check_circle' : 'radio_button_unchecked'} filled={Boolean(at)} className={`text-[22px] ${at ? 'text-brand' : 'text-outline'}`} />
                  <span className="min-w-0">
                    <span className={`block text-[14px] ${at ? 'font-semibold text-brand' : 'text-on-surface-variant'}`}>{step.label}</span>
                    <span className="block truncate text-[12px] text-outline">{at ? `${dayAndTime(at)}${data[step.by] ? ` • ${data[step.by]}` : ''}` : 'Not yet'}</span>
                  </span>
                </li>
              );
            })}
          </ol>
        )}
        {(data.reference || data.notes) && (
          <p className="text-[13px] text-on-surface-variant">
            {data.reference && <span className="font-medium">Ref {data.reference}. </span>}
            {data.notes}
          </p>
        )}
      </Card>

      <Card>
        <div className="flex flex-col divide-y divide-surface-container">
          {data.lines.map((l) => (
            <div key={l.id} className="flex items-center gap-3 py-3">
              <div className="min-w-0 flex-1">
                <div className="truncate text-[15px] font-medium text-on-surface">{l.name}</div>
                <div className="truncate text-[12px] text-outline">
                  {l.sku}
                  {l.label ? ` • ${l.label}` : ''}
                  {l.reason ? ` • ${l.reason}` : ''}
                </div>
              </div>
              <div className="tnum text-right text-[14px] text-on-surface">
                <div className="font-semibold">× {l.sent}</div>
                {l.received !== null && l.received !== l.sent && <div className="text-[12px] text-error">{l.received} arrived</div>}
              </div>
            </div>
          ))}
        </div>
      </Card>

      <div className="flex flex-wrap gap-2">
        {data.canSend && (
          <>
            <button type="button" disabled={busy} onClick={() => navigate(`/transfers/new?edit=${id}`)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-5 text-[14px] font-medium text-on-surface shadow-sm hover:bg-surface-container-low">
              <Icon name="edit" className="text-[18px]" />
              Edit
            </button>
            <button type="button" disabled={busy} onClick={() => void run(() => api.sendTransfer(id))} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-60">
              <Icon name="send" className="text-[18px]" />
              Send, taking the stock off the shelf
            </button>
          </>
        )}
        {data.canDispatch && (
          <button type="button" disabled={busy} onClick={() => void run(() => api.dispatchTransfer(id))} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-60">
            <Icon name="local_shipping" className="text-[18px]" />
            Mark out for delivery
          </button>
        )}
        {data.canReceive && (
          <button type="button" disabled={busy} onClick={() => setReceiving(true)} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-60">
            <Icon name="inventory" className="text-[18px]" />
            Receive
          </button>
        )}
        {data.canCancel && (
          <button type="button" disabled={busy} onClick={() => (row.status === 'Draft' ? void run(() => api.cancelTransfer(id, '')).then((ok) => ok && navigate('/transfers')) : setCancelling(true))} className="flex h-12 items-center gap-2 rounded-xl bg-white px-5 text-[14px] font-medium text-error shadow-sm hover:bg-error/10">
            <Icon name="block" className="text-[18px]" />
            {row.status === 'Draft' ? 'Delete the draft' : 'Cancel the transfer'}
          </button>
        )}
      </div>

      {receiving && (
        <DialogShell
          title={`Receive ${row.number}`}
          onClose={() => setReceiving(false)}
          error={problem}
          width="w-[520px]"
          footer={
            <div className="flex gap-2">
              <button type="button" onClick={() => setReceiving(false)} className="h-[56px] flex-1 rounded-xl border border-outline-variant text-[15px] font-semibold text-on-surface-variant">
                Cancel
              </button>
              <button type="button" disabled={busy} onClick={() => void receive()} className="flex h-[56px] flex-[2] items-center justify-center rounded-xl bg-brand text-[16px] font-semibold text-white disabled:opacity-60">
                {busy ? <Spinner /> : 'Add to this branch'}
              </button>
            </div>
          }
        >
          <p className="text-[13px] text-on-surface-variant">Count what arrived. If it differs from what was sent, say why.</p>
          {data.lines.map((l) => {
            const entry = got[l.id] ?? { received: String(l.sent), reason: '' };
            const differs = Number(entry.received) !== l.sent;
            return (
              <div key={l.id} className="flex flex-col gap-2 rounded-xl bg-surface-container-low p-3">
                <div className="flex items-center justify-between gap-3">
                  <span className="min-w-0 truncate text-[14px] font-medium text-on-surface">
                    {l.name}
                    {l.label ? ` • ${l.label}` : ''}
                  </span>
                  <span className="flex flex-shrink-0 items-center gap-2 text-[13px] text-outline">
                    sent {l.sent}
                    <input
                      type="number"
                      min={0}
                      max={l.sent}
                      inputMode="numeric"
                      value={entry.received}
                      onChange={(e) => setGot((g) => ({ ...g, [l.id]: { ...entry, received: e.target.value } }))}
                      aria-label={`Received of ${l.name}`}
                      className={`${fieldClass} tnum w-20 text-right`}
                    />
                  </span>
                </div>
                {differs && (
                  <input value={entry.reason} onChange={(e) => setGot((g) => ({ ...g, [l.id]: { ...entry, reason: e.target.value } }))} maxLength={200} placeholder="Why did a different number arrive?" aria-label={`Reason for ${l.name}`} className={fieldClass} />
                )}
              </div>
            );
          })}
        </DialogShell>
      )}

      {cancelling && (
        <DialogShell
          title={`Cancel ${row.number}?`}
          onClose={() => setCancelling(false)}
          error={problem}
          width="w-[420px]"
          footer={
            <div className="flex gap-2">
              <button type="button" onClick={() => setCancelling(false)} className="h-[56px] flex-1 rounded-xl border border-outline-variant text-[15px] font-semibold text-on-surface-variant">
                Keep it
              </button>
              <button type="button" disabled={busy || !reason.trim()} onClick={() => void run(() => api.cancelTransfer(id, reason.trim())).then((ok) => ok && setCancelling(false))} className="flex h-[56px] flex-[2] items-center justify-center rounded-xl bg-error text-[15px] font-semibold text-white disabled:opacity-50">
                {busy ? <Spinner /> : 'Cancel the transfer'}
              </button>
            </div>
          }
        >
          <p className="text-[14px] text-on-surface-variant">The stock goes back on this branch's shelf.</p>
          <input value={reason} onChange={(e) => setReason(e.target.value)} maxLength={200} placeholder="Why" aria-label="Reason" className={fieldClass} />
        </DialogShell>
      )}
    </FormPage>
  );
}

function Builder() {
  const navigate = useNavigate();
  const editing = Number(new URLSearchParams(window.location.search).get('edit')) || null;
  const branches = useAsync(() => api.transferBranches(), 'transfer-branches');
  // Separate-businesses mode: the other businesses, each with its branches. Empty (and the choice hidden) otherwise.
  const businesses = useAsync(() => api.transferBusinesses().catch(() => []), 'transfer-businesses');
  const [business, setBusiness] = useState('');
  const existing = useAsync<TransferDetail | null>(() => (editing ? api.transfer(editing) : Promise.resolve(null)), `transfer-edit:${editing}`);
  const [to, setTo] = useState('');
  const [reference, setReference] = useState('');
  const [notes, setNotes] = useState('');
  const [lines, setLines] = useState<DraftLine[]>([]);
  const [term, setTerm] = useState('');
  const [found, setFound] = useState<TransferProduct[]>([]);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  // A draft made by an earlier press of Save (a send that was refused leaves it behind) is edited, not copied.
  const [draftId, setDraftId] = useState<number | null>(editing);

  useEffect(() => {
    const d = existing.data;
    if (!d) return;
    setBusiness(d.row.businessCode ?? '');
    setTo(String(d.row.businessCode ? d.row.businessBranchId : d.row.toBranchId));
    setReference(d.reference ?? '');
    setNotes(d.notes ?? '');
    setLines(d.lines.map((l) => ({ productId: l.productId, options: l.options, name: l.label ? `${l.name} • ${l.label}` : l.name, quantity: l.sent })));
  }, [existing.data]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      api.transferStock(term.trim()).then(setFound, () => setFound([]));
    }, 250);
    return () => window.clearTimeout(timer);
  }, [term]);

  const add = (product: TransferProduct, variant: string, label: string) =>
    setLines((current) => {
      const at = current.findIndex((l) => l.productId === product.id && l.options === variant);
      if (at >= 0) return current.map((l, i) => (i === at ? { ...l, quantity: l.quantity + 1 } : l));
      return [...current, { productId: product.id, options: variant, name: label ? `${product.name} • ${label}` : product.name, quantity: 1 }];
    });

  const body = () => ({ toBranchId: Number(to), toBusiness: business || undefined, reference, notes, lines: lines.map((l) => ({ productId: l.productId, options: l.options, quantity: l.quantity })) });
  const save = async (andSend: boolean) => {
    setBusy(true);
    setProblem(null);
    try {
      let target = draftId;
      if (target) await api.saveTransfer(target, body());
      else {
        target = (await api.createTransfer(body())).id;
        setDraftId(target);
      }
      if (andSend) await api.sendTransfer(target);
      navigate(`/transfers/${target}`, { replace: true });
    } catch (caught) {
      setProblem(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };
  const ready = to !== '' && lines.length > 0 && lines.every((l) => l.quantity > 0);

  return (
    <FormPage title={editing ? 'Edit transfer' : 'New transfer'} back={editing ? `/transfers/${editing}` : '/transfers'} backLabel="the transfer">
      {problem && <Banner icon="error" onDismiss={() => setProblem(null)}>{problem}</Banner>}
      <Card>
        {(businesses.data?.length ?? 0) > 0 && (
          <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
            Business
            <select
              value={business}
              disabled={!!draftId}
              onChange={(e) => {
                setBusiness(e.target.value);
                setTo('');
              }}
              className={fieldClass}
            >
              <option value="">This business</option>
              {businesses.data?.map((b) => (
                <option key={b.code} value={b.code}>
                  {b.name}
                </option>
              ))}
            </select>
          </label>
        )}
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          Send to
          <select value={to} onChange={(e) => setTo(e.target.value)} className={fieldClass}>
            <option value="">Choose a branch</option>
            {(business ? (businesses.data?.find((b) => b.code === business)?.branches ?? []) : branches.data)?.map((b) => (
              <option key={b.id} value={b.id}>
                {b.name}
              </option>
            ))}
          </select>
        </label>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
            Reference (optional)
            <input value={reference} onChange={(e) => setReference(e.target.value)} maxLength={60} className={fieldClass} />
          </label>
          <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
            Notes (optional)
            <input value={notes} onChange={(e) => setNotes(e.target.value)} maxLength={300} className={fieldClass} />
          </label>
        </div>
      </Card>

      <Card>
        <h2 className="text-[14px] font-semibold text-on-surface">Items</h2>
        {lines.length === 0 && <p className="text-[13px] text-outline">Nothing added yet.</p>}
        {lines.map((l, i) => (
          <div key={`${l.productId}:${l.options}`} className="flex items-center gap-3">
            <span className="min-w-0 flex-1 truncate text-[14px] text-on-surface">{l.name}</span>
            <input
              type="number"
              min={1}
              inputMode="numeric"
              value={l.quantity}
              onChange={(e) => setLines((cur) => cur.map((x, j) => (j === i ? { ...x, quantity: Number(e.target.value) } : x)))}
              aria-label={`Quantity of ${l.name}`}
              className={`${fieldClass} tnum w-24 text-right`}
            />
            <button type="button" onClick={() => setLines((cur) => cur.filter((_, j) => j !== i))} aria-label={`Remove ${l.name}`} className="flex h-12 w-12 items-center justify-center rounded-xl text-outline hover:bg-surface-container-low">
              <Icon name="close" className="text-[20px]" />
            </button>
          </div>
        ))}

        <div className="flex flex-col gap-2 border-t border-surface-container pt-3">
          <label className="flex h-12 items-center gap-2 rounded-xl border border-outline-variant bg-white px-3 focus-within:border-brand">
            <Icon name="search" className="text-[18px] text-outline" />
            <input value={term} onChange={(e) => setTerm(e.target.value)} placeholder="Find a product by name or SKU" aria-label="Find a product" className="min-w-0 flex-1 border-0 bg-transparent text-[14px] outline-none placeholder:text-outline" />
          </label>
          {found.map((p) => (
            <div key={p.id} className="rounded-xl bg-surface-container-low p-3">
              <div className="truncate text-[14px] font-medium text-on-surface">{p.name}</div>
              <div className="mb-2 truncate text-[12px] text-outline">
                {p.sku} • {p.category}
              </div>
              <div className="flex flex-wrap gap-2">
                {p.stock.length === 0 && <span className="text-[12px] text-outline">No stock recorded at this branch.</span>}
                {p.stock.map((s) => (
                  <button
                    key={s.variant}
                    type="button"
                    disabled={s.quantity <= 0}
                    onClick={() => add(p, s.variant, s.label)}
                    className="flex min-h-11 items-center gap-2 rounded-xl bg-white px-3 text-[13px] text-on-surface shadow-sm hover:bg-brand-tint disabled:opacity-50"
                  >
                    <Icon name="add" className="text-[18px] text-brand" />
                    {s.label || 'Whole product'}
                    <span className="tnum text-outline">{s.quantity} here</span>
                  </button>
                ))}
              </div>
            </div>
          ))}
        </div>
      </Card>

      <div className="flex flex-wrap gap-2">
        <button type="button" disabled={!ready || busy} onClick={() => void save(false)} className="flex h-12 items-center gap-2 rounded-xl bg-white px-5 text-[14px] font-medium text-on-surface shadow-sm hover:bg-surface-container-low disabled:opacity-50">
          Save as a draft
        </button>
        <button type="button" disabled={!ready || busy} onClick={() => void save(true)} className="flex h-12 items-center gap-2 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-50">
          {busy ? <Spinner /> : <Icon name="send" className="text-[18px]" />}
          Save and send
        </button>
      </div>
    </FormPage>
  );
}
