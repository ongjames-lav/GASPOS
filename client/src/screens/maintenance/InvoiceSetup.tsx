import { useState } from 'react';
import { api, errorMessage } from '../../api';
import { useAsync } from '../../hooks';
import { InvoiceSlip } from '../../components/InvoiceSlip';
import { Card, Field, fieldClass } from '../../components/FormPage';
import { MaintenancePage } from '../../components/MaintenancePage';
import { Banner, Spinner } from '../../components/ui';
import { useSettings } from '../../state/settings';
import type { Invoice, InvoiceSetup as Setup, InvoiceTemplate, InvoiceTerminal, Settings } from '../../types';

type Switch = 'showSupplier' | 'showLogo' | 'showCashier' | 'showTerminal' | 'showSoldTo' | 'showVatBreakdown' | 'showWithholding' | 'autoPrint';
const SWITCHES: { key: Switch; label: string }[] = [
  { key: 'showLogo', label: 'Logo' },
  { key: 'showSupplier', label: 'Supplier and accreditation lines at the foot (RMO 24-2023)' },
  { key: 'showCashier', label: 'Cashier name' },
  { key: 'showTerminal', label: 'Terminal' },
  { key: 'showSoldTo', label: 'Sold to block' },
  { key: 'showVatBreakdown', label: 'Tax breakdown (VATable, VAT, zero-rated, exempt)' },
  { key: 'showWithholding', label: 'Withholding tax line' },
  { key: 'autoPrint', label: 'Print the invoice as soon as a sale is paid' },
];

/** What the invoice looks like with the draft applied: one sample sale, laid out the way a real one is. */
function sample(t: InvoiceTemplate, term: InvoiceTerminal | undefined, s: Settings): Invoice {
  const inclusive = s.pricesIncludeTax;
  return {
    header: {
      title: t.title,
      businessName: s.businessName,
      operatedBy: t.operatedBy,
      branch: term?.name ?? '',
      address: term?.address || s.address,
      phone: s.phone,
      taxIdLabel: s.taxIdLabel || 'TAX ID',
      vatRegistered: s.vatRegistered,
      birBranchCode: term?.birBranchCode ?? '00000',
      taxId: s.taxId,
      taxLabel: s.taxLabel || 'VAT',
      terminal: term?.terminalCode ?? '',
      machineId: term?.machineId ?? '',
      serialNumber: term?.serialNumber ?? '',
      ptuNumber: term?.ptuNumber ?? '',
      ptuDateIssued: term?.ptuDateIssued || null,
      resetCounter: 0,
      footerText: t.footerText,
      logoUrl: s.logoUrl,
      pricesIncludeTax: inclusive,
      showLogo: t.showLogo,
      showCashier: t.showCashier,
      showTerminal: t.showTerminal,
      showSoldTo: t.showSoldTo,
      showVatBreakdown: t.showVatBreakdown,
      showWithholding: t.showWithholding,
      businessStyle: t.businessStyle,
      supplierName: t.supplierName,
      supplierAddress: t.supplierAddress,
      supplierTin: t.supplierTin,
      accreditationNo: t.accreditationNo,
      accreditationIssued: t.accreditationIssued,
      accreditationValidUntil: t.accreditationValidUntil,
      showSupplier: t.showSupplier,
    },
    number: String(term?.nextInvoiceNo ?? 1).padStart(9, '0'),
    legacy: false,
    valid: Boolean(s.taxId && term?.ptuNumber && term.machineId),
    orderNumber: 'SAMPLE',
    resetCounter: '0000',
    cashier: 'Sample cashier',
    paidAt: new Date().toISOString(),
    lines: [{ name: 'Sample item', details: '', quantity: 2, unitPrice: 500, amount: 1000 }],
    totalSales: 1000,
    lessVat: inclusive ? 107.14 : 0,
    netOfVat: inclusive ? 892.86 : 1000,
    discountLabel: '',
    discountValue: 0,
    addVat: inclusive ? 0 : 120,
    withholding: 0,
    amountDue: inclusive ? 1000 : 1120,
    amountReceived: inclusive ? 1000 : 1120,
    change: 0,
    paymentMethod: 'CASH',
    discountFirst: false,
    vatableSales: inclusive ? 892.86 : 1000,
    vatAmount: inclusive ? 107.14 : 120,
    zeroRatedSales: 0,
    vatExemptSales: 0,
    soldTo: { name: '', tin: '', address: '', discountId: '' },
    pointsEarned: 0,
    card: null,
    pointsBalance: null,
    reprint: false,
    printedAt: null,
  };
}

/** Admin: the words on the sales invoice and each terminal's BIR details, with the invoice drawn beside the form. */
export function InvoiceSetup() {
  const setup = useAsync<Setup>(() => api.invoiceSetup(), 'invoice-setup-page');
  return (
    <MaintenancePage title="Invoice">
      {setup.error && <Banner icon="error">{setup.error}</Banner>}
      {setup.loading && !setup.data && <Spinner label="Loading the invoice setup" />}
      {setup.data && <Editor setup={setup.data} reload={setup.reload} />}
    </MaintenancePage>
  );
}

function Editor({ setup, reload }: { setup: Setup; reload: () => void }) {
  const { settings } = useSettings();
  const [template, setTemplate] = useState<InvoiceTemplate>(setup.template);
  const [drafts, setDrafts] = useState<Record<number, InvoiceTerminal>>(() => Object.fromEntries(setup.terminals.map((t) => [t.branchId, t])));
  const [branchId, setBranchId] = useState(setup.terminals[0]?.branchId ?? 0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState<string | null>(null);

  const terminal = drafts[branchId];
  const locked = setup.terminals.find((t) => t.branchId === branchId)?.locked ?? false;
  const edit = (patch: Partial<InvoiceTerminal>) => setDrafts((all) => ({ ...all, [branchId]: { ...all[branchId], ...patch } }));

  const run = async (what: string, work: () => Promise<unknown>) => {
    setBusy(true);
    setError(null);
    setSaved(null);
    try {
      await work();
      reload();
      setSaved(what);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  };

  const save = 'h-12 rounded-xl bg-brand px-6 text-[14px] font-semibold text-white disabled:opacity-50';

  return (
    <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-[minmax(0,1fr)_320px]">
      <div className="flex min-w-0 flex-col gap-4">
        {error && <Banner icon="error">{error}</Banner>}
        {saved && (
          <Banner tone="info" icon="check_circle" onDismiss={() => setSaved(null)}>
            {saved} saved.
          </Banner>
        )}

        <Card>
          <p className="text-[13px] text-outline">The business name, address and tax ID come from the Business profile.</p>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field label="Invoice title">
              <input value={template.title} onChange={(e) => setTemplate({ ...template, title: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="Own operated by">
              <input value={template.operatedBy} onChange={(e) => setTemplate({ ...template, operatedBy: e.target.value })} className={fieldClass} />
            </Field>
          </div>
          <Field label="Business style" hint="Printed under the business name when it differs from the registered name. Blank hides it.">
            <input value={template.businessStyle} onChange={(e) => setTemplate({ ...template, businessStyle: e.target.value })} className={fieldClass} />
          </Field>
          <Field label="Footer wording">
            <input value={template.footerText} onChange={(e) => setTemplate({ ...template, footerText: e.target.value })} className={fieldClass} />
          </Field>
          <p className="text-[13px] text-outline">The accredited POS supplier, printed at the foot of every invoice (RMO 24-2023).</p>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field label="Supplier name">
              <input value={template.supplierName} onChange={(e) => setTemplate({ ...template, supplierName: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="Supplier TIN with branch code">
              <input value={template.supplierTin} onChange={(e) => setTemplate({ ...template, supplierTin: e.target.value })} className={fieldClass} />
            </Field>
          </div>
          <Field label="Supplier address">
            <input value={template.supplierAddress} onChange={(e) => setTemplate({ ...template, supplierAddress: e.target.value })} className={fieldClass} />
          </Field>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            <Field label="Accreditation no.">
              <input value={template.accreditationNo} onChange={(e) => setTemplate({ ...template, accreditationNo: e.target.value })} className={fieldClass} />
            </Field>
            <Field label="Date issued">
              <input type="date" value={template.accreditationIssued ?? ''} onChange={(e) => setTemplate({ ...template, accreditationIssued: e.target.value || null })} className={fieldClass} />
            </Field>
            <Field label="Valid until">
              <input type="date" value={template.accreditationValidUntil ?? ''} onChange={(e) => setTemplate({ ...template, accreditationValidUntil: e.target.value || null })} className={fieldClass} />
            </Field>
          </div>
          {SWITCHES.map((toggle) => (
            <label key={toggle.key} className="flex h-11 items-center justify-between text-[14px] text-on-surface">
              {toggle.label}
              <input type="checkbox" checked={template[toggle.key]} onChange={(e) => setTemplate({ ...template, [toggle.key]: e.target.checked })} className="h-5 w-5 accent-brand" />
            </label>
          ))}
          <div>
            <button type="button" disabled={busy} onClick={() => void run('Invoice wording', () => api.saveInvoiceTemplate(template))} className={save}>
              Save wording
            </button>
          </div>
        </Card>

        {terminal && (
          <Card>
            <Field label="Terminal">
              <select value={branchId} onChange={(e) => setBranchId(Number(e.target.value))} className={fieldClass}>
                {setup.terminals.map((t) => (
                  <option key={t.branchId} value={t.branchId}>
                    {t.name} {t.terminalCode && `· ${t.terminalCode}`}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="Address on the invoice" hint="Blank uses the business address.">
              <input value={terminal.address} onChange={(e) => edit({ address: e.target.value })} className={fieldClass} />
            </Field>
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <Field label="PTU number">
                <input value={terminal.ptuNumber} onChange={(e) => edit({ ptuNumber: e.target.value })} className={fieldClass} />
              </Field>
              <Field label="PTU date issued">
                <input type="date" value={terminal.ptuDateIssued ?? ''} onChange={(e) => edit({ ptuDateIssued: e.target.value || null })} className={fieldClass} />
              </Field>
              <Field label="POS MIN">
                <input value={terminal.machineId} onChange={(e) => edit({ machineId: e.target.value })} className={fieldClass} />
              </Field>
              <Field label="POS serial number">
                <input value={terminal.serialNumber} onChange={(e) => edit({ serialNumber: e.target.value })} className={fieldClass} />
              </Field>
              <Field label="Next invoice number" hint={locked ? 'Locked: this terminal has issued invoices.' : 'Set before the first invoice; locked after.'}>
                <input
                  type="number"
                  min={1}
                  disabled={locked}
                  value={terminal.nextInvoiceNo}
                  onChange={(e) => edit({ nextInvoiceNo: Number(e.target.value) })}
                  className={`${fieldClass} tnum disabled:opacity-60`}
                />
              </Field>
            </div>
            <div>
              <button
                type="button"
                disabled={busy}
                onClick={() =>
                  void run('Terminal', () =>
                    api.saveInvoiceTerminal(branchId, {
                      address: terminal.address,
                      ptuNumber: terminal.ptuNumber,
                      ptuDateIssued: terminal.ptuDateIssued,
                      machineId: terminal.machineId,
                      serialNumber: terminal.serialNumber,
                      nextInvoiceNo: terminal.nextInvoiceNo,
                    }),
                  )
                }
                className={save}
              >
                Save terminal
              </button>
            </div>
          </Card>
        )}
      </div>

      <div className="sticky top-[92px] overflow-hidden rounded-[18px] bg-surface-container-low py-4">
        <InvoiceSlip invoice={sample(template, terminal, settings)} />
      </div>
    </div>
  );
}
