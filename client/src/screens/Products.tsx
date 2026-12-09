import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, downloadCsv, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { MaintenancePage } from '../components/MaintenancePage';
import { ScopeBar } from '../components/ScopeBar';
import { formatMoney } from '../format';
import { Scoped, useScope } from './admin/business';
import { Overlay } from '../components/Overlay';
import { Pagination } from '../components/Pagination';
import { Banner, Chip, EmptyState, Icon, Segmented, Spinner } from '../components/ui';
import { assetUrl } from '../paths';
import { imageFiles, shrinkPhoto } from '../photo';
import type { ProductRow, StockFilter } from '../types';

/** Five across, seven down. */
const PAGE = 35;
/** Matches the server's LowStock: at or below this many on hand a product is running low. */
const LOW = 5;

/** The catalogue as cards you can add to, open, retire and count stock in; prices live on Products > Prices (route-guarded by products.manage). */
export function Products() {
  return (
    <Scoped>
      <ProductsView />
    </Scoped>
  );
}

function ProductsView() {
  const navigate = useNavigate();
  const { business, branch } = useScope();
  const viewing = business !== null;
  const [term, setTerm] = useState('');
  const [search, setSearch] = useState('');
  const [inactive, setInactive] = useState(false);
  const [category, setCategory] = useState('');
  const [stock, setStock] = useState<StockFilter>('all');
  const [page, setPage] = useState(1);
  const [adjusting, setAdjusting] = useState<ProductRow | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [photos, setPhotos] = useState<string | null>(null);
  const photoInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(term.trim());
      setPage(1);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [term]);

  const filter = { q: search, includeInactive: inactive, category, stock, page, size: PAGE };
  // A new search or filter starts again at the first page.
  const show = (next: StockFilter) => {
    setStock(next);
    setPage(1);
  };
  const list = useAsync(() => api.manageProducts(filter, business ?? undefined, branch ?? undefined), `${business}:${branch}:${JSON.stringify(filter)}`);
  // Head office with separate businesses: which of these products each business carries.
  const skus = (list.data?.rows ?? []).map((r) => r.sku);
  const carried = useAsync(() => (viewing || skus.length === 0 ? Promise.resolve(null) : api.hqProductPresence(skus).catch(() => null)), `presence:${skus.join(',')}:${viewing}`);
  const categories = useAsync(() => api.categories(), 'categories');

  const download = async (path: string, file: string) => {
    setError(null);
    try {
      await downloadCsv(path, file);
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  // Each photo is named by its product's SKU or barcode; one request per photo, so a big batch never times out.
  const addPhotos = async (files: File[]) => {
    if (files.length === 0) return;
    setError(null);
    const missed: string[] = [];
    for (const [index, file] of files.entries()) {
      setPhotos(`Adding photo ${index + 1} of ${files.length}...`);
      try {
        await api.matchProductImage(await shrinkPhoto(file), file.name);
      } catch (caught) {
        missed.push(`${file.name} (${errorMessage(caught)})`);
      }
    }
    const added = files.length - missed.length;
    setPhotos(`Added ${added} photo${added === 1 ? '' : 's'}.${missed.length ? ` Not added: ${missed.join(', ')}` : ''}`);
    list.reload();
  };

  return (
    <div
      className="flex min-h-full flex-col bg-surface"
      onDragOver={(event) => event.preventDefault()}
      onDrop={(event) => {
        event.preventDefault();
        void addPhotos(imageFiles(event.dataTransfer.files));
      }}
    >
      <MaintenancePage title="Shop products">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className={`flex flex-wrap items-center gap-2 ${viewing ? 'hidden' : ''}`}>
            <button type="button" onClick={() => void download('api/export/products', 'products.csv')} className={ghost}>
              <Icon name="download" className="text-[18px]" />
              Export products
            </button>
            <button type="button" onClick={() => void download('api/export/stock', 'stock.csv')} className={ghost}>
              <Icon name="download" className="text-[18px]" />
              Export stock
            </button>
            <button type="button" onClick={() => photoInput.current?.click()} className={ghost} title="Name each file by SKU or barcode">
              <Icon name="add_photo_alternate" className="text-[18px]" />
              Add photos
            </button>
            <input
              ref={photoInput}
              type="file"
              multiple
              accept="image/png,image/jpeg,image/webp"
              className="sr-only"
              onChange={(event) => {
                const files = imageFiles(event.target.files);
                event.target.value = '';
                void addPhotos(files);
              }}
            />
            <button type="button" onClick={() => navigate('/import')} className={ghost}>
              <Icon name="upload_file" className="text-[18px]" />
              Import
            </button>
            <button
              type="button"
              onClick={() => navigate('/products/new')}
              className="flex h-12 items-center gap-1.5 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white"
            >
              <Icon name="add" className="text-[20px]" />
              New product
            </button>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-3">
          <label className="flex h-12 flex-1 items-center gap-2 rounded-xl bg-white px-3 shadow-sm">
            <Icon name="search" className="text-[20px] text-outline" />
            <input
              value={term}
              onChange={(event) => setTerm(event.target.value)}
              placeholder="Name, SKU, barcode or category"
              aria-label="Search products"
              className="min-w-0 flex-1 border-0 bg-transparent text-[15px] outline-none placeholder:text-outline"
            />
          </label>
          <select
            value={category}
            onChange={(event) => {
              setCategory(event.target.value);
              setPage(1);
            }}
            aria-label="Category"
            className="h-12 rounded-xl bg-white px-3 text-[14px] text-on-surface shadow-sm outline-none"
          >
            <option value="">All categories</option>
            {categories.data?.map((c) => (
              <option key={c.id} value={c.name}>
                {c.name}
              </option>
            ))}
          </select>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <Chip active={stock === 'all'} onClick={() => show('all')}>
            All
          </Chip>
          <Chip active={stock === 'low'} onClick={() => show('low')}>
            Running low <span className="tnum ml-1 opacity-70">{list.data?.low ?? ''}</span>
          </Chip>
          <Chip active={stock === 'out'} onClick={() => show('out')}>
            Out of stock <span className="tnum ml-1 opacity-70">{list.data?.out ?? ''}</span>
          </Chip>
          <span className="flex-1" />
          <Chip active={inactive} onClick={() => {
              setInactive(!inactive);
              setPage(1);
            }}>
            Include retired
          </Chip>
        </div>

        <ScopeBar branchPermission={viewing ? 'products.manage' : undefined} />
        {viewing && (
          <Banner tone="info" icon="visibility">
            You are looking at this business's own products. Counts can be changed here; prices and stock levels are changed under Head office.
          </Banner>
        )}
        {(error || list.error) && <Banner icon="error">{error ?? list.error}</Banner>}
        {photos && (
          <Banner tone="info" icon="photo_library" onDismiss={() => setPhotos(null)}>
            {photos}
          </Banner>
        )}

        {list.loading && !list.data && <Spinner label="Loading products" />}
        {!list.loading && list.data?.rows.length === 0 && (
          <EmptyState icon="inventory_2" title="No products found" hint="Add one, or import a file." />
        )}
        <div className={`grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3 ${list.loading ? 'opacity-60' : ''}`}>
          {list.data?.rows.map((row) => (
            <Tile
              key={row.id}
              row={row}
              readOnly={viewing}
              carriedBy={carried.data ? (carried.data.presence[row.sku] ?? []) : null}
              businesses={carried.data?.businesses ?? []}
              onOpen={() => navigate(`/products/${row.id}`)}
              onCount={() => setAdjusting(row)}
            />
          ))}
        </div>
        {list.data && <Pagination page={page} total={list.data.total} onPage={setPage} size={PAGE} />}
      </MaintenancePage>

      {adjusting && (
        <StockDialog
          row={adjusting}
          business={business ?? undefined}
          branch={branch ?? undefined}
          onClose={() => setAdjusting(null)}
          onSaved={() => {
            setAdjusting(null);
            void list.refresh();
          }}
        />
      )}
    </div>
  );
}

const ghost = 'flex h-12 items-center gap-1.5 rounded-xl bg-surface-container-low px-3 text-[13px] font-medium text-on-surface hover:bg-surface-container';

/** One product as a card: tap it to open it, the count to adjust the stock here. */
function Tile({
  row,
  readOnly,
  carriedBy,
  businesses,
  onOpen,
  onCount,
}: {
  row: ProductRow;
  readOnly: boolean;
  carriedBy: { code: string; price: number; active: boolean; onHand: number }[] | null;
  businesses: { code: string; name: string }[];
  onOpen: () => void;
  onCount: () => void;
}) {
  const names = new Map(businesses.map((b) => [b.code, b.name]));
  const where = (carriedBy ?? []).map((c) => `${names.get(c.code) ?? c.code}: ${formatMoney(c.price)}, ${c.onHand} on hand${c.active ? '' : ', retired'}`).join('\n');
  return (
    <div className={`flex gap-2.5 rounded-2xl bg-white p-2.5 shadow-tile ${row.active ? '' : 'opacity-60'}`}>
      <button
        type="button"
        onClick={onOpen}
        tabIndex={-1}
        aria-hidden="true"
        className="flex h-14 w-14 flex-shrink-0 items-center justify-center overflow-hidden rounded-xl bg-surface-container-low"
      >
        {row.imageUrl ? (
          <img src={assetUrl(row.imageUrl)} alt="" loading="lazy" className="h-full w-full object-cover" />
        ) : (
          <Icon name="image" className="text-[22px] text-outline-variant" />
        )}
      </button>
      <div className="flex min-w-0 flex-1 flex-col">
        <button type="button" onClick={onOpen} disabled={readOnly} className="min-w-0 text-left disabled:cursor-default">
          <span className="line-clamp-2 text-[13px] font-medium leading-snug text-on-surface hover:text-brand">{row.name}</span>
          <span className="block truncate text-[11px] text-outline">{row.sku}</span>
          <span className="tnum block truncate text-[12px] font-semibold text-on-surface">{formatMoney(row.price)}</span>
        </button>
        <div className="mt-auto flex items-center justify-between gap-2 pt-1">
          <span className="truncate text-[11px] text-on-surface-variant">
            {row.active ? row.category : 'Retired'}
          </span>
          {/* The ::after widens the small pill to a full tap target. */}
          <button
            type="button"
            onClick={onCount}
            aria-label={`Adjust stock of ${row.name}`}
            className={`tnum relative flex-shrink-0 rounded-md bg-surface-container-low px-2 py-0.5 text-[12px] font-semibold after:absolute after:-inset-3 after:content-[''] hover:bg-surface-container ${stockTone(row.onHand)}`}
          >
            {row.onHand ?? '—'}
          </button>
        </div>
        {carriedBy && businesses.length > 0 && (
          <span
            title={where || 'No business carries this product yet'}
            className={`mt-1 truncate text-[11px] ${carriedBy.length === 0 ? 'text-amber-warn' : 'text-outline'}`}
          >
            {carriedBy.length === 0 ? 'In no business yet' : `In ${carriedBy.length} of ${businesses.length} businesses`}
          </span>
        )}
      </div>
    </div>
  );
}

const stockTone = (onHand: number | null) =>
  onHand === null || onHand <= 0 ? 'text-error' : onHand <= LOW ? 'text-amber-warn' : 'text-on-surface';

type Move = 'add' | 'remove' | 'set';
const REASONS: Record<Move, string> = { add: 'Delivery received', remove: 'Damaged', set: 'Stock take' };

/** Counts stock in, out or over at this branch; the reason goes to the audit trail the stock reports read. */
function StockDialog({ row, business, branch, onClose, onSaved }: { row: ProductRow; business?: string; branch?: number; onClose: () => void; onSaved: () => void }) {
  const [move, setMove] = useState<Move>('add');
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState(REASONS.add);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const now = row.onHand ?? 0;
  const entered = Math.floor(Number(amount));
  const next = move === 'add' ? now + entered : move === 'remove' ? now - entered : entered;
  const valid = amount.trim() !== '' && entered >= 0 && next >= 0 && reason.trim() !== '';

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.adjustStock(row.id, '', next, reason.trim(), business, branch);
      onSaved();
    } catch (caught) {
      setError(errorMessage(caught));
      setBusy(false);
    }
  };

  return (
    <Overlay onClose={onClose} className="items-center justify-center">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (valid && !busy) void save();
        }}
        className="flex w-[440px] max-w-[calc(100%-1.5rem)] flex-col gap-4 rounded-[20px] bg-white p-6 shadow-sheet"
      >
        <div>
          <h2 className="truncate font-serif text-[20px] text-on-surface">{row.name}</h2>
          <p className="tnum text-[13px] text-outline">{now} on hand here</p>
        </div>
        <Segmented
          options={[
            { value: 'add', label: 'Add' },
            { value: 'remove', label: 'Remove' },
            { value: 'set', label: 'Set count' },
          ]}
          value={move}
          onChange={(value) => {
            setMove(value);
            setReason(REASONS[value]);
          }}
        />
        <input
          autoFocus
          type="number"
          min={0}
          step={1}
          inputMode="numeric"
          value={amount}
          onChange={(event) => setAmount(event.target.value)}
          aria-label={move === 'set' ? 'New count' : 'Quantity'}
          placeholder={move === 'set' ? 'New count' : 'Quantity'}
          className="tnum h-12 rounded-xl border border-outline-variant px-3 text-[18px] outline-none focus:border-brand"
        />
        <input
          value={reason}
          onChange={(event) => setReason(event.target.value)}
          aria-label="Reason"
          list="stock-reasons"
          className="h-12 rounded-xl border border-outline-variant px-3 text-[14px] outline-none focus:border-brand"
        />
        <datalist id="stock-reasons">
          {['Delivery received', 'Customer return', 'Damaged', 'Lost', 'Display unit', 'Stock take', 'Correction'].map((r) => (
            <option key={r} value={r} />
          ))}
        </datalist>
        {error && <Banner icon="error">{error}</Banner>}
        <div className="flex items-center justify-between gap-3">
          <span className={`tnum text-[14px] ${next < 0 ? 'text-error' : 'text-on-surface-variant'}`}>
            {amount.trim() !== '' && `${now} → ${next}`}
          </span>
          <div className="flex gap-2">
            <button type="button" onClick={onClose} className={ghost}>
              Cancel
            </button>
            <button
              type="submit"
              disabled={!valid || busy}
              className="h-12 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-50"
            >
              Save
            </button>
          </div>
        </div>
      </form>
    </Overlay>
  );
}
