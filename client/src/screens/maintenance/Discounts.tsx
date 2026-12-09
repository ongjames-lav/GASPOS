import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, RowScroll, actionClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner } from '../../components/ui';
import type { SpecialDiscount } from '../../types';

/** The statutory discounts (SC, PWD ...) a till can claim. Customer groups have their own page. */
export function Discounts() {
  return (
    <MaintenancePage title="Discounts">
      <Card>
        <StatutoryEditor />
      </Card>
    </MaintenancePage>
  );
}

/**
 * Statutory discounts claimed with an ID at the till. "Tax-exempt" takes the tax off before the percent (SC, PWD);
 * otherwise it is a plain percent off. Each order keeps what applied when it was sold.
 */
function StatutoryEditor() {
  const types = useAsync<SpecialDiscount[]>(() => api.specialDiscounts(), 'special-discounts');
  const [error, setError] = useState<string | null>(null);
  const [code, setCode] = useState('');
  const input = 'h-11 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

  const save = async (row: Omit<SpecialDiscount, 'id'> & { id?: number }) => {
    setError(null);
    try {
      await api.saveSpecialDiscount(row);
      types.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <div className="flex flex-col gap-2">
      <div className="text-[12px] text-outline">Statutory discounts (SC, PWD ...)</div>
      {error && <Banner icon="error">{error}</Banner>}
      <RowScroll min="min-w-[640px]">
      <div className="grid grid-cols-[72px_1fr_80px_104px_88px_auto] gap-2 text-[12px] font-medium text-outline" aria-hidden="true">
        <span>Code</span>
        <span>Name</span>
        <span>%</span>
        <span>Tax-exempt</span>
        <span>In use</span>
        <span className="w-[72px]" />
      </div>
      {types.data?.map((t) => <StatutoryRow key={`${t.id}:${t.code}:${t.percent}:${t.vatExempt}:${t.isActive}`} row={t} onSave={save} />)}
      </RowScroll>
      <div className="grid grid-cols-[1fr_auto] items-end gap-2">
        <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
          New code
          <input value={code} onChange={(e) => setCode(e.target.value)} className={input} />
        </label>
        <button
          type="button"
          disabled={!code.trim()}
          onClick={() =>
            void save({ code: code.trim(), name: code.trim(), percent: 20, vatExempt: false, isActive: true, sort: (types.data?.length ?? 0) + 1 }).then(() =>
              setCode(''),
            )
          }
          className={actionClass}
        >
          Add discount
        </button>
      </div>
    </div>
  );
}

function StatutoryRow({ row, onSave }: { row: SpecialDiscount; onSave: (row: SpecialDiscount) => Promise<void> }) {
  const [draft, setDraft] = useState(row);
  const input = 'h-11 min-w-0 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';
  const set = (patch: Partial<SpecialDiscount>) => setDraft((d) => ({ ...d, ...patch }));

  return (
    <div className="grid grid-cols-[72px_1fr_80px_104px_88px_auto] items-center gap-2">
      <input value={draft.code} onChange={(e) => set({ code: e.target.value })} aria-label="Code" className={input} />
      <input value={draft.name} onChange={(e) => set({ name: e.target.value })} aria-label="Name" className={input} />
      <input value={draft.percent} onChange={(e) => set({ percent: Number(e.target.value) })} inputMode="decimal" aria-label="Percent" className={`tnum ${input}`} />
      <input type="checkbox" checked={draft.vatExempt} onChange={(e) => set({ vatExempt: e.target.checked })} aria-label="Tax-exempt" className="h-5 w-5 accent-brand" />
      <input type="checkbox" checked={draft.isActive} onChange={(e) => set({ isActive: e.target.checked })} aria-label="In use" className="h-5 w-5 accent-brand" />
      <button type="button" onClick={() => void onSave(draft)} className={`${actionClass} w-[72px]`}>
        Save
      </button>
    </div>
  );
}
