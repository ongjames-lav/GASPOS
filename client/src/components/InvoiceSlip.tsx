import { formatMoney } from '../format';
import { logoSrc } from '../paths';
import { useSettings } from '../state/settings';
import type { Invoice } from '../types';

/**
 * The BIR sales invoice on an 80 mm slip, drawn from what the server worked out. Used by the print page and by the
 * Maintenance preview, so what the admin edits is what prints.
 */
export function InvoiceSlip({ invoice: i }: { invoice: Invoice }) {
  const { settings } = useSettings();
  const h = i.header;
  const stamp = (iso: string) =>
    new Intl.DateTimeFormat(settings.locale || undefined, {
      timeZone: settings.timeZone || undefined,
      dateStyle: 'medium',
      timeStyle: 'medium',
    }).format(new Date(iso));
  const day = (iso: string) => new Intl.DateTimeFormat(settings.locale || undefined, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(iso));
  const tax = h.taxLabel || 'VAT';
  const money = (value: number) => formatMoney(value || 0);

  const discount = (
    <>
      <Pair label="Less Discount" value={i.discountLabel} />
      <Pair label="Discount Value" value={money(i.discountValue)} />
    </>
  );
  const vat = (
    <>
      <Pair label={`Less: ${tax}`} value={money(i.lessVat)} />
      <Pair label={`Net of ${tax} Amount`} value={money(i.netOfVat)} />
    </>
  );

  return (
    <article className="mx-auto mb-8 w-[72mm] bg-white p-[4mm] font-mono text-[11px] leading-snug text-black shadow-sm print:m-0 print:w-auto print:p-0 print:shadow-none">
      <header className="flex flex-col items-center gap-0.5 text-center">
        {h.showLogo && h.logoUrl && <img src={logoSrc(h.logoUrl)} alt="" className="mb-1 max-h-[18mm] max-w-[50mm]" />}
        <div className="text-[13px] font-bold uppercase">{h.businessName}</div>
        {h.businessStyle && <div className="uppercase">{h.businessStyle}</div>}
        {h.address && <div className="whitespace-pre-line uppercase">{h.address}</div>}
        {h.phone && <div>{h.phone}</div>}
        {h.operatedBy && <div className="uppercase">Own operated by: {h.operatedBy}</div>}
        <div>
          {h.vatRegistered == null ? h.taxIdLabel : h.vatRegistered ? 'VAT REG TIN' : 'NON VAT REG TIN'}: {h.taxId || '—'}
          {h.taxId && h.vatRegistered != null && h.birBranchCode ? `-${h.birBranchCode}` : ''}
        </div>
        <div>POS MIN: {h.machineId || '—'}</div>
        <div>POS S/N: {h.serialNumber || '—'}</div>
      </header>

      <Rule />
      <div className="text-center text-[12px] font-bold uppercase">
        {h.title} NO. {i.number}
      </div>
      {i.voided && (
        <div className="mt-0.5 text-center">
          <div className="text-[15px] font-bold">*** VOID ***</div>
          {i.voidReason && <div className="text-[10px]">{i.voidReason}</div>}
        </div>
      )}
      {i.reprint && (
        <div className="mt-0.5 text-center">
          <div className="text-[13px] font-bold">REPRINT</div>
          {i.printedAt && <div className="text-[10px]">Printed {stamp(i.printedAt)}</div>}
        </div>
      )}
      <Rule />

      {h.showCashier && <Pair label="Cashier Name" value={i.cashier} />}
      <Pair label="Reset Counter" value={i.resetCounter} />
      {h.showTerminal && <Pair label="Terminal" value={h.terminal} />}
      <Pair label="Date/Time" value={stamp(i.paidAt)} />
      <Rule />

      <div className="flex justify-between font-bold">
        <span>Item</span>
        <span>Amount</span>
      </div>
      {i.lines.map((line, index) => (
        <div key={index} className="mb-1">
          <div className="break-words">{line.name}</div>
          {line.details && <div className="break-words text-[10px]">{line.details}</div>}
          <Pair label={`  ${line.unit === 'L' ? line.quantity.toFixed(3) : line.quantity} ${line.unit ?? ''} × ${line.unit === 'L' && line.unitPrice * 100 % 1 > 0 ? line.unitPrice.toFixed(3) : money(line.unitPrice)}`} value={money(line.amount)} />
        </div>
      ))}
      <Rule />

      <Pair label={`Total Sales (${tax}-${h.pricesIncludeTax ? 'Inc' : 'Excl'})`} value={money(i.totalSales)} />
      {i.discountFirst ? discount : null}
      {vat}
      {i.discountFirst ? null : discount}
      <Pair label={`Add ${tax}`} value={money(i.addVat)} />
      {h.showWithholding && <Pair label="Less Withholding Tax" value={money(i.withholding)} />}
      <Pair label="Total Amount Due" value={money(i.amountDue)} bold />
      <Rule />

      <Pair label="Amount Received" value={money(i.amountReceived)} />
      <Pair label="Change" value={money(i.change)} />
      <Pair label="Payment Method" value={i.paymentMethod} />
      {i.voided && (i.tenders ?? []).map((t, k) => <Pair key={`refund-${k}`} label={`Refunded ${t.label}`} value={money(t.amount)} />)}
      {(i.tenders?.length ?? 0) > 1 && (
        <>
          {i.tenders!.map((t, k) => t.tendered > 0 ? (
            <div key={k}>
              <Pair label={`  ${t.label} tendered`} value={money(t.tendered)} />
              {t.change > 0 && <Pair label={`  ${t.label} change`} value={money(t.change)} />}
              <Pair label={`  Net ${t.label.toLowerCase()} collected`} value={money(t.amount)} />
            </div>
          ) : <Pair key={k} label={`  ${t.label} charged`} value={money(t.amount)} />)}
          <Pair label="Total Paid" value={money(i.tenders!.reduce((sum, t) => sum + t.amount, 0))} />
        </>
      )}
      {i.card && <Pair label="Member Card" value={`•• ${i.card}`} />}
      {i.pointsEarned > 0 && <Pair label="Points Earned" value={String(i.pointsEarned)} />}
      {i.pointsBalance !== null && <Pair label="Points Balance" value={String(i.pointsBalance)} />}

      {h.showVatBreakdown && (
        <>
          <Rule />
          <Pair label={`${tax}able Sales`} value={money(i.vatableSales)} />
          <Pair label={`${tax} Amount`} value={money(i.vatAmount)} />
          <Pair label="Zero Rated Sales" value={money(i.zeroRatedSales)} />
          <Pair label={`${tax}-Exempt Sales`} value={money(i.vatExemptSales)} />
        </>
      )}

      {h.showSoldTo && (
        <>
          <Rule />
          <div className="font-bold">SOLD TO</div>
          <Blank label="Name" value={i.soldTo.name} />
          <Blank label="TIN" value={i.soldTo.tin} />
          <Blank label="Business Address" value={i.soldTo.address} />
          <Blank label="Business Style" value="" />
          <Blank label="Disc. ID" value={i.soldTo.discountId} />
          <div className="mt-5 border-t border-black pt-0.5 text-center text-[10px]">Signature</div>
        </>
      )}

      <Rule />
      <footer className="flex flex-col items-center gap-0.5 text-center">
        <div>PTU NO: {h.ptuNumber || '—'}</div>
        {h.ptuDateIssued && <div>DATE ISSUED: {day(h.ptuDateIssued)}</div>}
        {h.showSupplier !== false && h.supplierName && (
          <div className="mt-1 flex flex-col items-center gap-0.5 uppercase">
            <div>{h.supplierName}</div>
            {h.supplierAddress && <div className="whitespace-pre-line">{h.supplierAddress}</div>}
            {h.supplierTin && <div>TIN: {h.supplierTin}</div>}
            {h.accreditationNo && <div>ACCREDITATION NO: {h.accreditationNo}</div>}
            {h.accreditationIssued && <div>DATE ISSUED: {day(h.accreditationIssued)}</div>}
            {h.accreditationValidUntil && <div>VALID UNTIL: {day(h.accreditationValidUntil)}</div>}
          </div>
        )}
        {i.valid ? (
          h.footerText && <div className="mt-1 whitespace-pre-line uppercase">{h.footerText}</div>
        ) : (
          <div className="mt-1 font-bold uppercase">This is not a valid sales invoice</div>
        )}
      </footer>
    </article>
  );
}

function Pair({ label, value, bold = false }: { label: string; value: string; bold?: boolean }) {
  // A long value (a discount's wording) goes on its own lines under the label instead of running off the 80 mm paper.
  const long = value.length > 18;
  return (
    <div className={`flex ${long ? 'flex-col' : 'justify-between gap-2'} ${bold ? 'text-[13px] font-bold' : ''}`}>
      <span className="whitespace-pre-wrap">{label}</span>
      <span className={`tnum ${long ? 'break-words' : 'whitespace-nowrap text-right'}`}>{value}</span>
    </div>
  );
}

/** A "SOLD TO" line: what is known, or a line to write on. */
function Blank({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex gap-1">
      <span className="whitespace-nowrap">{label}:</span>
      <span className={`min-w-0 flex-1 break-words ${value ? '' : 'border-b border-black'}`}>{value || ' '}</span>
    </div>
  );
}

function Rule() {
  return <div className="my-1.5 border-t border-dashed border-black" />;
}
