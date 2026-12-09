import { useEffect, useState, type ReactNode } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { useWishlist } from '../state/wishlist';
import { GoalBanner } from './GoalBanner';
import { BrandMark, Icon } from './ui';

/** Client-mode header: brand (home), search, the client's list, and the associate's way back in. */
export function ClientHeader({ scanSlot }: { scanSlot?: ReactNode }) {
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const { lines, lastAdded } = useWishlist();
  const count = lines.reduce((sum, line) => sum + line.quantity, 0);
  const [bump, setBump] = useState(0);
  useEffect(() => {
    if (lastAdded) setBump(lastAdded.n);
  }, [lastAdded]);
  const query = params.get('q') ?? '';

  return (
    <header className="sticky top-0 z-40 border-b border-outline-variant/30 bg-surface-container-lowest/90 backdrop-blur-md">
      <div className="flex h-[76px] items-center gap-5 px-6">
        <Link to="/client" aria-label="Shop by room" className="flex-shrink-0">
          <BrandMark />
        </Link>

        <form
          role="search"
          className="flex h-14 flex-1 items-center gap-2 rounded-full border-2 border-brand bg-white pr-2 pl-4"
          onSubmit={(event) => {
            event.preventDefault();
            const term = String(new FormData(event.currentTarget).get('q') ?? '').trim();
            if (term) navigate(`/client/products?q=${encodeURIComponent(term)}`);
          }}
        >
          <Icon name="search" className="text-[22px] text-outline" />
          <input
            key={query}
            name="q"
            type="search"
            defaultValue={query}
            placeholder='Search "rattan pendant", "outdoor", "fan with light"…'
            aria-label="Search fixtures"
            className="min-w-0 flex-1 border-0 bg-transparent text-[16px] text-on-surface outline-none placeholder:text-outline"
          />
          {scanSlot}
        </form>

        <Link
          to="/client/my-list"
          data-wishlist-pill
          key={bump}
          className={`${bump ? 'animate-bump ' : ''}flex h-12 flex-shrink-0 items-center gap-2 rounded-full bg-brand px-5 text-[15px] font-semibold text-white shadow-action`}
        >
          <Icon name="favorite" filled className="text-[20px]" />
          <span className="tnum">My list ({count})</span>
        </Link>

        <Link
          to="/client/waiting"
          aria-label="Staff"
          title="Staff"
          className="flex h-12 w-12 flex-shrink-0 items-center justify-center rounded-full text-outline transition-colors hover:bg-surface-container hover:text-on-surface"
        >
          <Icon name="badge" className="text-[22px]" />
        </Link>
      </div>
      {count > 0 && <GoalBanner className="mx-6 mb-3" />}
    </header>
  );
}
