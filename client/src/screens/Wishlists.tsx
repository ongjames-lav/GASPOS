import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { maskMobile, relativeTime } from '../format';
import { assetUrl } from '../paths';
import { AppHeader } from '../components/AppHeader';
import { Banner, EmptyState, Spinner } from '../components/ui';
import { claimProblem, useOrder } from '../state/order';

/** Lists clients saved on the showroom tablet that nobody has turned into an order yet. */
export function Wishlists() {
  const navigate = useNavigate();
  const { claim, busy } = useOrder();
  const lists = useAsync(() => api.unclaimedWishlists(), 'wishlists-unclaimed');
  const [problem, setProblem] = useState<string | null>(null);

  const claimAsWalkIn = async (id: number) => {
    setProblem(null);
    const outcome = await claim(id, null);
    if (outcome.kind === 'claimed') {
      navigate('/order', { state: { skipped: outcome.skipped } });
      return;
    }
    setProblem(claimProblem(outcome));
    void lists.refresh();
  };

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <AppHeader />
      <main className="mx-auto flex w-full max-w-[860px] flex-1 flex-col gap-4 px-6 py-5">
        <h1 className="font-serif text-[24px] text-on-surface">Client wishlists</h1>
        {problem && <Banner icon="error">{problem}</Banner>}
        {lists.error && <Banner icon="error">{lists.error}</Banner>}
        {lists.loading && !lists.data && <Spinner label="Loading wishlists" />}
        {lists.data?.length === 0 && <EmptyState icon="favorite" title="No unclaimed wishlists" hint="Lists clients save on the tablet appear here." />}

        {lists.data?.map((list) => (
          <article key={list.id} className="flex flex-col gap-3 rounded-[18px] bg-white p-4 shadow-tile">
            <div className="flex items-center justify-between gap-3">
              <div className="flex flex-col">
                <span className="text-[15px] font-semibold text-on-surface">
                  {list.itemCount} item{list.itemCount === 1 ? '' : 's'}
                  {list.mobile ? ` · ${maskMobile(list.mobile)}` : ''}
                </span>
                <span className="text-[13px] text-outline">{relativeTime(list.createdAt)}</span>
              </div>
              <div className="flex gap-2">
                <button
                  type="button"
                  disabled={busy}
                  onClick={() => void claimAsWalkIn(list.id)}
                  className="h-12 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-50"
                >
                  Claim as walk-in
                </button>
                <Link
                  to={`/customers?wishlist=${list.id}${list.mobile ? `&q=${encodeURIComponent(list.mobile)}` : ''}`}
                  className="flex h-12 items-center rounded-xl bg-surface-container-low px-5 text-[14px] font-medium text-on-surface"
                >
                  Claim for a client
                </Link>
              </div>
            </div>
            <ul className="flex flex-wrap gap-2">
              {list.lines.map((line) => (
                <li key={`${line.productId}|${line.options.map((o) => o.value).join('|')}`} className="flex items-center gap-2 rounded-xl bg-surface-container-low py-1.5 pr-3 pl-1.5">
                  <img src={assetUrl(line.imageUrl)} alt="" className="h-9 w-9 rounded-lg bg-white object-contain" onError={(event) => (event.currentTarget.style.visibility = 'hidden')} />
                  <span className="text-[13px] text-on-surface">
                    {line.name}
                    {line.quantity > 1 && <span className="tnum text-outline"> × {line.quantity}</span>}
                  </span>
                </li>
              ))}
            </ul>
          </article>
        ))}
      </main>
    </div>
  );
}
