import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { Card, Field, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, EmptyState, Spinner } from '../../components/ui';
import type { Category } from '../../types';

/** The product categories. Renaming one renames it on every product in it; an empty one can be deleted. */
export function Categories() {
  const list = useAsync(() => api.categories(), 'maintenance-categories');
  const [name, setName] = useState('');
  const [error, setError] = useState<string | null>(null);

  const run = async (work: () => Promise<unknown>) => {
    setError(null);
    try {
      await work();
      list.reload();
    } catch (caught) {
      setError(errorMessage(caught));
    }
  };

  return (
    <MaintenancePage title="Categories">
      {error && <Banner icon="error">{error}</Banner>}
      {list.error && <Banner icon="error">{list.error}</Banner>}

      <Card>
        <div className="grid grid-cols-[1fr_auto] items-end gap-3">
          <Field label="New category">
            <input value={name} onChange={(event) => setName(event.target.value)} className={fieldClass} />
          </Field>
          <button
            type="button"
            disabled={name.trim() === ''}
            onClick={() =>
              void run(async () => {
                await api.createCategory(name.trim());
                setName('');
              })
            }
            className="h-11 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-50"
          >
            Add category
          </button>
        </div>
      </Card>

      <Card>
        {list.loading && !list.data && <Spinner label="Loading categories" />}
        {list.data && list.data.length === 0 && <EmptyState icon="category" title="No categories yet" hint="They appear as products are added." />}
        {list.data && list.data.length > 0 && (
          <>
            <div className="grid grid-cols-[1fr_96px_auto_auto] gap-3 text-[12px] font-medium text-outline" aria-hidden="true">
              <span>Name</span>
              <span>Products</span>
              <span className="w-[86px]" />
              <span className="w-[76px]" />
            </div>
            {list.data.map((category) => (
              <CategoryRow
                key={`${category.id}:${category.name}`}
                category={category}
                onRename={(next) => run(() => api.renameCategory(category.id, next))}
                onDelete={() => run(() => api.deleteCategory(category.id))}
              />
            ))}
          </>
        )}
      </Card>
    </MaintenancePage>
  );
}

function CategoryRow({ category, onRename, onDelete }: { category: Category; onRename: (name: string) => Promise<void>; onDelete: () => Promise<void> }) {
  const [name, setName] = useState(category.name);

  return (
    <div className="grid grid-cols-[1fr_96px_auto_auto] items-center gap-3">
      <input value={name} onChange={(event) => setName(event.target.value)} aria-label="Category name" className={fieldClass} />
      <span className="tnum text-[14px] text-on-surface-variant">{category.productCount}</span>
      <button
        type="button"
        disabled={name.trim() === category.name || name.trim() === ''}
        onClick={() => void onRename(name.trim())}
        className="h-11 w-[86px] rounded-xl bg-surface-container-low text-[13px] font-medium text-on-surface disabled:opacity-50"
      >
        Rename
      </button>
      <button
        type="button"
        disabled={category.productCount > 0}
        title={category.productCount > 0 ? 'Move its products to another category first' : undefined}
        onClick={() => void onDelete()}
        className="h-11 w-[76px] rounded-xl text-[13px] font-medium text-error disabled:opacity-40"
      >
        Delete
      </button>
    </div>
  );
}
