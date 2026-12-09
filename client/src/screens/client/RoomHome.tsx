import { Link, useNavigate } from 'react-router-dom';
import { api } from '../../api';
import { useAsync } from '../../hooks';
import { assetUrl } from '../../paths';
import type { ProductSummary } from '../../types';
import { ClientHeader } from '../../components/ClientHeader';
import { ScanButton } from '../../components/ScanButton';
import { EmptyState, Icon, Spinner } from '../../components/ui';

/** The rooms a homeowner thinks in, first; anything an import adds follows in catalogue order. */
const ROOM_ORDER = ['Living', 'Dining', 'Bedroom', 'Outdoor', 'Kitchen'];

function roomTiles(products: ProductSummary[]): { room: string; imageUrl: string }[] {
  const firstImage = new Map<string, string>();
  for (const product of products) {
    for (const room of product.rooms) if (!firstImage.has(room)) firstImage.set(room, product.imageUrl);
  }

  const rank = (room: string) => {
    const index = ROOM_ORDER.indexOf(room);
    return index < 0 ? ROOM_ORDER.length : index;
  };

  // Array.sort is stable, so unranked rooms keep the order they were first seen in.
  return [...firstImage.keys()]
    .sort((a, b) => rank(a) - rank(b))
    .map((room) => ({ room, imageUrl: firstImage.get(room)! }));
}

export function RoomHome() {
  const navigate = useNavigate();
  const { data: products, loading, error } = useAsync(() => api.products(), 'all');
  const tiles = products ? roomTiles(products) : [];

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <ClientHeader scanSlot={<ScanButton onSku={(sku) => navigate(`/client/products?sku=${encodeURIComponent(sku)}`)} />} />

      <main className="mx-auto w-full max-w-[1280px] flex flex-1 flex-col gap-5 px-6 py-6">
        <h1 className="font-serif text-[30px] leading-tight text-on-surface">What are you lighting today?</h1>

        {loading && <Spinner label="Loading rooms" />}

        {error && <EmptyState icon="wifi_off" title="This item isn't available right now" />}

        {products && tiles.length === 0 && (
          <EmptyState icon="chair" title="Browse every fixture" hint="Tap Browse all categories below." />
        )}

        {tiles.length > 0 && (
          <div className="grid min-h-[520px] flex-1 auto-rows-fr grid-cols-[2fr_1fr_1fr] gap-4">
            {tiles.map((tile, index) => (
              <Link
                key={tile.room}
                to={`/client/products?room=${encodeURIComponent(tile.room)}`}
                className={`group relative flex items-end overflow-hidden rounded-2xl bg-surface-container shadow-tile ${
                  index === 0 ? 'row-span-2' : ''
                }`}
              >
                <img
                  src={assetUrl(tile.imageUrl)}
                  alt=""
                  className="absolute inset-0 h-full w-full object-cover transition-transform duration-500 group-hover:scale-105"
                />
                <span className="absolute inset-0 bg-gradient-to-t from-black/60 via-black/10 to-transparent" />
                <span
                  className={`relative p-5 font-serif font-semibold text-white ${
                    index === 0 ? 'text-[34px]' : 'text-[24px]'
                  }`}
                >
                  {tile.room}
                </span>
              </Link>
            ))}
          </div>
        )}

        <Link
          to="/client/products"
          className="flex h-14 items-center justify-center gap-2 self-start rounded-full border border-outline-variant bg-white px-6 text-[15px] font-semibold text-on-surface shadow-sm transition-colors hover:bg-surface-container-low"
        >
          <Icon name="grid_view" className="text-[20px] text-brand" />
          Browse all categories
        </Link>
      </main>
    </div>
  );
}
