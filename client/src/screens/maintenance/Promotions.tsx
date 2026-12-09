import { useNavigate } from 'react-router-dom';
import { api } from '../../api';
import { useAsync } from '../../hooks';
import { Card, RowScroll } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, EmptyState, Spinner } from '../../components/ui';
import { dateOnly } from '../../format';
import type { Promotion, PromotionKind } from '../../types';

export const KIND_LABELS: Record<PromotionKind, string> = {
  PriceOverride: 'Promo price',
  PercentOff: 'Percent off',
  BuyXGetY: 'Buy X get Y',
  Bundle: 'Bundle',
  SpendGoal: 'Spend goal',
};

function status(p: Promotion): string {
  if (!p.isActive) return 'Off';
  if (p.runningNow) return 'Running';
  return p.endsOn < new Date().toISOString().slice(0, 10) ? 'Ended' : 'Scheduled';
}

/** The promotions: what each one is, when it runs, and how much of its limit is used. */
export function Promotions() {
  const navigate = useNavigate();
  const list = useAsync(() => api.promotions(), 'maintenance-promotions');

  return (
    <MaintenancePage
      title="Promotions"
      actions={
        <button
          type="button"
          onClick={() => navigate('/maintenance/promotions/new')}
          className="h-11 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white"
        >
          New promotion
        </button>
      }
    >
      {list.error && <Banner icon="error">{list.error}</Banner>}
      <Card>
        {list.loading && !list.data && <Spinner label="Loading promotions" />}
        {list.data && list.data.length === 0 && <EmptyState icon="sell" title="No promotions yet" />}
        {list.data && list.data.length > 0 && (
          <RowScroll min="min-w-[680px]">
            <div className="grid grid-cols-[1fr_110px_210px_70px_80px] gap-3 text-[12px] font-medium text-outline" aria-hidden="true">
              <span>Name</span>
              <span>Kind</span>
              <span>Dates</span>
              <span>Used</span>
              <span>Status</span>
            </div>
            {list.data.map((p) => (
              <button
                key={p.id}
                type="button"
                onClick={() => navigate(`/maintenance/promotions/${p.id}`)}
                className="grid min-h-12 grid-cols-[1fr_110px_210px_70px_80px] items-center gap-3 rounded-xl text-left text-[14px] hover:bg-surface-container-low"
              >
                <span className="truncate font-medium text-on-surface">
                  {p.name}
                  {p.code && <span className="ml-2 text-[12px] text-outline">{p.code}</span>}
                </span>
                <span className="text-on-surface-variant">{KIND_LABELS[p.kind]}</span>
                <span className="tnum text-on-surface-variant">
                  {dateOnly(p.startsOn)} – {dateOnly(p.endsOn)}
                </span>
                <span className="tnum text-on-surface-variant">
                  {p.used}
                  {p.limit != null && ` / ${p.limit}`}
                </span>
                <span className={p.runningNow && p.isActive ? 'font-medium text-brand' : 'text-outline'}>{status(p)}</span>
              </button>
            ))}
          </RowScroll>
        )}
      </Card>
    </MaintenancePage>
  );
}
