import { Fragment, useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { Card, FormPage } from '../components/FormPage';
import { Banner, Icon, Spinner } from '../components/ui';
import { RETAIL_BARCODES, ScanButton } from '../components/ScanButton';
import { assetUrl } from '../paths';
import { imageFiles, shrinkPhoto } from '../photo';
import { useSettings } from '../state/settings';
import { ProductLocation } from './ProductLocation';
import type { ProductAdmin, TaxClass } from '../types';

const field = 'h-11 rounded-xl border border-outline-variant bg-white px-3 text-[14px] text-on-surface outline-none focus:border-brand';

const BLANK: ProductAdmin = {
  id: 0, sku: '', name: '', category: '', price: 0, cost: 0, barcode: '', unit: 'pc', taxClassId: null,
  active: true, description: '', attributes: '', options: '', stock: [], imageUrl: '', otherBranches: [], minStock: null, maxStock: null,
};

/** /products/new or /products/:id (route-guarded by products.manage). */
export function ProductEdit() {
  const { id } = useParams();
  const isNew = id === 'new';
  const loaded = useAsync<ProductAdmin>(() => (isNew ? Promise.resolve({ ...BLANK }) : api.manageProduct(Number(id))), `product-edit:${id}`);

  return loaded.data ? (
    <ProductForm key={id} product={loaded.data} />
  ) : (
    <FormPage maintenance title={isNew ? 'New product' : 'Product'} back="/products" backLabel="products">
      {loaded.error ? <Banner icon="error">{loaded.error}</Banner> : <Spinner label="Loading the product" />}
    </FormPage>
  );
}

/** One product, as a page: its details and its stock count at the signed-in branch. Prices are set on Products > Prices; a new product takes its first price here. */
function ProductForm({ product }: { product: ProductAdmin }) {
  const navigate = useNavigate();
  const { settings } = useSettings();
  const taxClasses = useAsync<TaxClass[]>(() => api.taxClasses(), 'tax-classes');
  const categories = useAsync(() => api.categories(), 'categories-list');
  const units = useAsync(() => api.units(), 'station-units');
  const [draft, setDraft] = useState<ProductAdmin>(product);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  // A new product's photo waits here until the product exists.
  const [pendingPhoto, setPendingPhoto] = useState<Blob | null>(null);
  const isNew = product.id === 0;

  const set = <K extends keyof ProductAdmin>(key: K, value: ProductAdmin[K]) => setDraft((current) => ({ ...current, [key]: value }));

  const pickPhoto = async (file: File) => {
    setError(null);
    const photo = await shrinkPhoto(file);
    if (isNew) return setPendingPhoto(photo);
    try {
      // Only the photo changes, so unsaved edits in the form stay.
      set('imageUrl', (await api.uploadProductImage(product.id, photo)).imageUrl);
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  const removePhoto = async () => {
    if (isNew) return setPendingPhoto(null);
    try {
      set('imageUrl', (await api.removeProductImage(product.id)).imageUrl);
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const saved = isNew ? await api.createProduct(draft) : await api.updateProduct(product.id, draft);
      if (isNew) {
        if (pendingPhoto) await api.uploadProductImage(saved.id, pendingPhoto);
        // Stay on the new product, now with an id, so its stock can be counted.
        navigate(`/products/${saved.id}`, { replace: true });
        return;
      }
      setDraft(saved);
      setNotice(`Saved ${saved.name}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  const text = (key: 'sku' | 'name' | 'category' | 'barcode' | 'unit', label: string, placeholder?: string) => (
    <label className="flex flex-col gap-1 text-[12px] text-outline">
      {label}
      <input
        value={draft[key]}
        onChange={(event) => set(key, event.target.value)}
        list={key === 'category' ? 'category-options' : key === 'unit' ? 'units-options' : undefined}
        placeholder={placeholder}
        className={field}
      />
    </label>
  );
  const money = (key: 'price', label: string) => (
    <label className="flex flex-col gap-1 text-[12px] text-outline">
      {label}
      <input
        type="number"
        min={0}
        step="0.01"
        inputMode="decimal"
        value={draft[key]}
        onChange={(event) => set(key, Number(event.target.value))}
        className={`${field} tnum`}
      />
    </label>
  );

  return (
    <FormPage maintenance
      title={isNew ? 'New product' : draft.name || 'Product'}
      back="/products"
      backLabel="products"
      actions={
        <button
          type="button"
          disabled={busy}
          onClick={() => void save()}
          className="flex h-12 items-center gap-2 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50"
        >
          {busy && <Spinner />}
          {isNew ? 'Add product' : 'Save changes'}
        </button>
      }
    >
      {notice && (
        <Banner tone="info" icon="check_circle" onDismiss={() => setNotice(null)}>
          {notice}
        </Banner>
      )}
      <datalist id="units-options">
        {units.data?.filter((unit) => unit.code !== 'L').map((unit) => <option key={unit.code} value={unit.code}>{unit.name}</option>)}
      </datalist>
      <datalist id="category-options">
        {categories.data?.map((category) => (
          <option key={category.id} value={category.name} />
        ))}
      </datalist>
      <Card>
      {error && <Banner icon="error">{error}</Banner>}

      <div className="flex gap-4">
        <PhotoField imageUrl={draft.imageUrl} pending={pendingPhoto} onPick={(file) => void pickPhoto(file)} onRemove={() => void removePhoto()} />
        <div className="grid flex-1 grid-cols-1 content-start gap-3 sm:grid-cols-2">
          {text('name', 'Name')}
          {text('category', 'Category')}
          {text('sku', 'SKU', isNew ? 'Automatic from the category' : undefined)}
          <div className="flex items-end gap-1">
            <div className="flex-1">{text('barcode', 'Barcode')}</div>
            <ScanButton formats={RETAIL_BARCODES} label="Scan the barcode" onSku={(code) => set('barcode', code)} />
          </div>
        </div>
      </div>

      <div className={`grid gap-3 ${isNew ? 'grid-cols-1 sm:grid-cols-3' : 'grid-cols-1 sm:grid-cols-2'}`}>
        {isNew && money('price', `Price (${settings.pricesIncludeTax ? 'tax included' : 'before tax'})`)}
        <label className="flex flex-col gap-1 text-[12px] text-outline">
          Tax class
          <select
            value={draft.taxClassId ?? ''}
            onChange={(event) => set('taxClassId', event.target.value === '' ? null : Number(event.target.value))}
            className={field}
          >
            <option value="">Business default</option>
            {taxClasses.data?.map((tax) => (
              <option key={tax.id} value={tax.id}>
                {tax.name} ({Math.round(tax.rate * 10000) / 100}%)
              </option>
            ))}
          </select>
        </label>
        {text('unit', 'Unit (pc, kg, box...)')}
      </div>

      <div className="flex items-center justify-end text-[13px]">
        <label className="flex items-center gap-2 text-on-surface">
          Sold in the shop
          <input type="checkbox" checked={draft.active} onChange={(event) => set('active', event.target.checked)} className="h-5 w-5 accent-brand" />
        </label>
      </div>

      <label className="flex flex-col gap-1 text-[12px] text-outline">
        Description
        <textarea value={draft.description} onChange={(event) => set('description', event.target.value)} rows={2} className={`${field} h-auto py-2`} />
      </label>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <label className="flex flex-col gap-1 text-[12px] text-outline">
          Specifications, one per line (Material: Brass)
          <textarea value={draft.attributes} onChange={(event) => set('attributes', event.target.value)} rows={4} className={`${field} h-auto py-2`} />
        </label>
        <label className="flex flex-col gap-1 text-[12px] text-outline">
          Choices, one per line (Size: S|M|L)
          <textarea value={draft.options} onChange={(event) => set('options', event.target.value)} rows={4} className={`${field} h-auto py-2`} />
        </label>
      </div>

      {!isNew && <StockCounts product={draft} onChange={(stock) => set('stock', stock)} />}
      </Card>
    </FormPage>
  );
}

/** Tap to pick (a tablet offers its camera) or drop a photo; a new product's photo is shown here until it is saved. */
function PhotoField({ imageUrl, pending, onPick, onRemove }: { imageUrl: string; pending: Blob | null; onPick: (file: File) => void; onRemove: () => void }) {
  const [over, setOver] = useState(false);
  const [preview, setPreview] = useState<string | null>(null);

  useEffect(() => {
    if (!pending) return setPreview(null);
    const url = URL.createObjectURL(pending);
    setPreview(url);
    return () => URL.revokeObjectURL(url);
  }, [pending]);

  const src = preview ?? (imageUrl ? assetUrl(imageUrl) : null);

  return (
    <div className="flex w-40 flex-shrink-0 flex-col gap-1">
      <label
        onDragOver={(event) => {
          event.preventDefault();
          setOver(true);
        }}
        onDragLeave={() => setOver(false)}
        onDrop={(event) => {
          event.preventDefault();
          setOver(false);
          const [file] = imageFiles(event.dataTransfer.files);
          if (file) onPick(file);
        }}
        className={`flex aspect-square cursor-pointer items-center justify-center overflow-hidden rounded-xl border-2 border-dashed ${over ? 'border-brand bg-surface-container-low' : 'border-outline-variant'}`}
      >
        {src ? (
          <img src={src} alt="Product photo" className="h-full w-full object-cover" />
        ) : (
          <span className="flex flex-col items-center gap-1 text-[12px] text-outline">
            <Icon name="add_a_photo" className="text-[28px]" />
            Add photo
          </span>
        )}
        <input
          type="file"
          accept="image/png,image/jpeg,image/webp"
          className="sr-only"
          onChange={(event) => {
            const [file] = imageFiles(event.target.files);
            event.target.value = '';
            if (file) onPick(file);
          }}
        />
      </label>
      {src && (
        <button type="button" onClick={onRemove} className="h-9 text-[12px] font-medium text-outline hover:text-on-surface">
          Remove photo
        </button>
      )}
    </div>
  );
}

/** This branch's counts. Each row is set on its own, with the reason recorded in the audit trail. */
function StockCounts({ product, onChange }: { product: ProductAdmin; onChange: (stock: ProductAdmin['stock']) => void }) {
  const [reason, setReason] = useState('');
  const [counts, setCounts] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  // No row yet: offer the whole product, or each variant of a product that has choices.
  const rows: ProductAdmin['stock'] = product.stock.length > 0 ? product.stock : [{ variant: '', label: 'Whole product', quantity: 0, aisle: '', zoneId: null, pinX: null, pinY: null }];
  const plan = useAsync(() => api.floorPlan(), 'floorplan');
  const merge = (saved: ProductAdmin['stock'][number]) =>
    onChange([...product.stock.filter((row) => row.variant !== saved.variant), saved].sort((a, b) => a.variant.localeCompare(b.variant)));

  // "Add" counts a delivery on top of what is there; "Set" is a stock take. An empty reason says which.
  const apply = async (row: ProductAdmin['stock'][number], add: boolean) => {
    const variant = row.variant;
    const entered = Number(counts[variant]);
    setBusy(true);
    setError(null);
    try {
      const saved = await api.adjustStock(
        product.id,
        variant,
        add ? row.quantity + entered : entered,
        reason.trim() || (add ? 'Delivery received' : 'Stock take'),
      );
      merge(saved);
      setCounts((current) => ({ ...current, [variant]: add ? '' : String(saved.quantity) }));
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="flex flex-col gap-2 border-t border-surface-container pt-3">
      <h3 className="text-[14px] font-semibold text-on-surface">Stock at this branch</h3>
      {error && <Banner icon="error">{error}</Banner>}
      <label className="flex flex-col gap-1 text-[12px] text-outline">
        Reason (optional)
        <input value={reason} onChange={(event) => setReason(event.target.value)} placeholder="Delivery received / Stock take" className={field} />
      </label>
      {rows.map((row) => (
        <Fragment key={row.variant}>
        <div className="flex items-center gap-3">
          <span className="flex-1 text-[14px] text-on-surface">{row.label || 'Whole product'}</span>
          <span className="tnum text-[14px] text-on-surface-variant">{row.quantity} on hand</span>
          <input
            type="number"
            min={0}
            inputMode="numeric"
            placeholder="Qty"
            value={counts[row.variant] ?? ''}
            onChange={(event) => setCounts((current) => ({ ...current, [row.variant]: event.target.value }))}
            aria-label={`Count for ${row.label || 'whole product'}`}
            className={`${field} tnum w-28 text-right`}
          />
          <button
            type="button"
            disabled={busy || !counts[row.variant]}
            onClick={() => void apply(row, true)}
            className="h-11 rounded-xl bg-brand px-4 text-[13px] font-semibold text-white disabled:opacity-50"
          >
            Add
          </button>
          <button
            type="button"
            disabled={busy || !counts[row.variant]}
            onClick={() => void apply(row, false)}
            className="h-11 rounded-xl bg-surface-container-low px-4 text-[13px] font-medium text-on-surface disabled:opacity-50"
          >
            Set count
          </button>
        </div>
        {plan.data && <ProductLocation productId={product.id} row={row} plan={plan.data} onSaved={merge} />}
        </Fragment>
      ))}
      {product.otherBranches.length > 0 && (
        <div className="flex flex-wrap gap-x-5 gap-y-1 pt-1 text-[13px] text-outline">
          {product.otherBranches.map((other) => (
            <span key={other.branch}>
              {other.branch} <span className="tnum font-semibold text-on-surface-variant">{other.quantity}</span>
            </span>
          ))}
        </div>
      )}
      {product.options.trim() !== '' && product.stock.length === 0 && (
        <p className="text-[12px] text-outline">
          To count by choice (size, colour...), load stock with the Import screen's variant column.
        </p>
      )}
    </section>
  );
}
