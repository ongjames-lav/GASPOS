import { useState } from 'react';
import { api, errorMessage } from '../api';
import { MaintenancePage } from '../components/MaintenancePage';
import { Banner, Icon, Spinner } from '../components/ui';
import { useAuth } from '../state/auth';
import type { ImportResult } from '../types';

/** The header row decides which kind of file it is (the server matches it case-insensitively). */
const FORMATS = [
  {
    kind: 'Products',
    header:
      'sku,name,category,price,image,barcode,unit,cost,active,description,rooms,attr:Material,opt:Colour\n' +
      'TEE-001,Plain tee,Apparel,350,tee.jpg,4801234567890,pc,180,yes,Soft cotton tee,,Cotton,Red|Blue|Black',
    note: 'The first five columns are required; the rest are optional and any attr:<name> or opt:<name> column may be added. attr: columns are facts shown on the product and compare sheet; opt: columns are choices, values separated by "|" (Red|Blue|Black, first is the default). The image is a file name in the shop photo folder. cost is what you pay per unit; active is yes or no (no retires the product). Importing a product that already exists updates it by SKU, so this is also how you change many prices at once. A missing column, or a blank image, leaves that field alone. Export products on the Products screen gives you this file with your current data. The older lighting header (finishes, colorTemps, sizes, …) still imports.',
  },
  {
    kind: 'Stock',
    header: 'sku,branch,quantity,aisle,zone,pinX,pinY,variant',
    note: 'branch is the branch code; zone is a floor zone name of that branch. To change every count in one go, use Export stock on the Products screen, edit the quantities and import it back. variant is optional: name every option, e.g. Size: M|Colour: Red, to count that combination on its own. Once a product has variant rows at a branch, a combination without a row counts as out of stock there.',
  },
  {
    kind: 'Zones',
    header: 'branch,zone,x,y,width,height,sort',
    note: 'A row with the zone name _plan sets the branch plan size (width and height).',
  },
];

/** The header (and example row) as a file to fill in; the BOM lets Excel open it as UTF-8. */
function downloadTemplate(kind: string, header: string) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(new Blob(['\ufeff', header, '\r\n'], { type: 'text/csv;charset=utf-8' }));
  link.download = `${kind.toLowerCase()}-template.csv`;
  link.click();
  URL.revokeObjectURL(link.href);
}

/** Only this many skipped rows are listed; the file's own row numbers locate the rest. */
const SHOWN_SKIPS = 100;

/** Manager-only: load the catalogue, stock and floor plan from CSV files saved from Excel. */
export function Import() {
  const manager = useAuth().can('products.manage');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<{ file: string; data: ImportResult } | null>(null);
  const [checkFirst, setCheckFirst] = useState(true);
  const [pending, setPending] = useState<File | null>(null);

  const upload = async (file: File | undefined, preview = checkFirst) => {
    if (!file) return;
    setBusy(true);
    setError(null);
    setResult(null);
    setPending(null);
    try {
      const data = await api.importCsv(file, preview);
      setResult({ file: file.name, data });
      if (preview) setPending(file); // kept so "Import now" saves exactly what was checked
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <MaintenancePage title="Import products">

        {!manager ? (
          <Banner icon="lock" tone="warn">
            Only a manager or admin can import. Ask your manager to sign in.
          </Banner>
        ) : (
          <>
            <label className="flex min-h-[120px] cursor-pointer flex-col items-center justify-center gap-2 rounded-[18px] border-2 border-dashed border-outline-variant bg-white p-6 text-center">
              <Icon name="upload_file" className="text-[32px] text-brand" />
              <span className="text-[15px] font-semibold text-on-surface">Choose a CSV file</span>
              <span className="text-[12px] text-outline">Products, stock or zones — the first line says which</span>
              <input
                type="file"
                accept=".csv,text/csv"
                disabled={busy}
                className="sr-only"
                onChange={(event) => {
                  void upload(event.target.files?.[0]);
                  event.target.value = '';
                }}
              />
            </label>

            <label className="flex items-center gap-2 text-[14px] text-on-surface">
              <input type="checkbox" checked={checkFirst} onChange={(e) => setCheckFirst(e.target.checked)} className="h-5 w-5 accent-brand" />
              Check the file first: nothing is saved until you confirm
            </label>

            {busy && <Spinner label="Importing" />}
            {error && (
              <Banner icon="error" onDismiss={() => setError(null)}>
                {error}
              </Banner>
            )}

            {result && (
              <section className="rounded-[18px] bg-white p-5 shadow-tile">
                <h2 className="text-[12px] font-semibold text-outline">
                  {result.file} — {result.data.kind}
                </h2>
                <p className="tnum mt-1 text-[16px] text-on-surface">
                  {result.data.preview && <span className="mr-2 rounded-full bg-amber-tint px-2.5 py-0.5 text-[12px] font-semibold text-amber-warn">Checked, not saved</span>}
                  <strong>{result.data.inserted}</strong> {result.data.preview ? 'would be added' : 'added'}, <strong>{result.data.updated}</strong>{' '}
                  {result.data.preview ? 'would be updated' : 'updated'}, <strong>{result.data.skipped.length}</strong> {result.data.preview ? 'would be skipped' : 'skipped'}
                </p>
                {result.data.preview && pending && (
                  <div className="mt-3 flex flex-wrap gap-2">
                    <button type="button" disabled={busy} onClick={() => void upload(pending, false)} className="h-12 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white disabled:opacity-60">
                      Import now
                    </button>
                    <button type="button" onClick={() => { setPending(null); setResult(null); }} className="h-12 rounded-xl px-4 text-[14px] font-medium text-on-surface-variant hover:bg-surface-container-low">
                      Cancel
                    </button>
                  </div>
                )}
                {result.data.skipped.length > 0 && (
                  <table className="mt-3 w-full text-left text-[13px]">
                    <thead className="text-[11px] text-outline">
                      <tr>
                        <th className="w-20 py-1">Row</th>
                        <th className="py-1">Why it was skipped</th>
                      </tr>
                    </thead>
                    <tbody>
                      {result.data.skipped.slice(0, SHOWN_SKIPS).map((skip) => (
                        <tr key={`${skip.row}-${skip.reason}`} className="border-t border-surface-container">
                          <td className="tnum py-1.5">{skip.row}</td>
                          <td className="py-1.5">{skip.reason}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
                {result.data.skipped.length > SHOWN_SKIPS && (
                  <p className="mt-2 text-[12px] text-outline">
                    …and {result.data.skipped.length - SHOWN_SKIPS} more. Fix these and import the file again: rows
                    already imported are updated, not duplicated.
                  </p>
                )}
              </section>
            )}

            <section className="rounded-[18px] bg-white p-5 shadow-tile">
              <h2 className="text-[12px] font-semibold text-outline">File formats</h2>
              <ul className="mt-2 space-y-3">
                {FORMATS.map((format) => (
                  <li key={format.kind}>
                    <div className="flex items-center justify-between">
                      <span className="text-[14px] font-semibold text-on-surface">{format.kind}</span>
                      <button
                        type="button"
                        onClick={() => downloadTemplate(format.kind, format.header)}
                        className="flex h-9 items-center gap-1 rounded-lg px-2 text-[12px] font-medium text-brand hover:bg-surface-container-low"
                      >
                        <Icon name="download" className="text-[16px]" />
                        Template
                      </button>
                    </div>
                    <code className="block overflow-x-auto rounded-lg bg-surface-container-low p-2 text-[11px] whitespace-pre">
                      {format.header}
                    </code>
                    <div className="mt-1 text-[12px] text-outline">{format.note}</div>
                  </li>
                ))}
              </ul>
            </section>
          </>
        )}
    </MaintenancePage>
  );
}
