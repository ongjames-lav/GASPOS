import { assetUrl } from '../paths';
import { NotValidForInputTax } from '../components/SlipPage';
import { useNavigate, useParams } from 'react-router-dom';
import { api } from '../api';
import { useAsync } from '../hooks';
import { dateOnly, formatMoney } from '../format';
import { BrandMark, Banner, Icon, Spinner } from '../components/ui';
import { useSettings, taxCaption } from '../state/settings';


/** One A4 page for a quote (or any order): the associate prints it or saves it as a PDF. */
export function QuotePrint() {
  const { settings } = useSettings();
  const { number = '' } = useParams();
  const navigate = useNavigate();
  const { data: order, loading, error } = useAsync(() => api.order(number), number);

  return (
    <div className="min-h-full bg-surface-container-low print:bg-white">
      <div className="mx-auto flex max-w-[210mm] items-center gap-3 px-4 py-4 print:hidden">
        <button
          type="button"
          onClick={() => navigate(-1)}
          className="flex h-12 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm"
        >
          <Icon name="arrow_back" className="text-[18px]" />
          Back
        </button>
        <button
          type="button"
          onClick={() => window.print()}
          disabled={!order}
          className="ml-auto flex h-12 items-center gap-2 rounded-xl bg-brand px-4 text-[14px] font-semibold text-white disabled:opacity-60"
        >
          <Icon name="print" className="text-[18px]" />
          Print / Save as PDF
        </button>
      </div>

      {loading && <Spinner label="Loading quotation" />}
      {error && (
        <div className="mx-auto max-w-[210mm] px-4 print:hidden">
          <Banner icon="error">{error}</Banner>
        </div>
      )}

      {order && (
        <article className="mx-auto mb-8 min-h-[270mm] max-w-[210mm] bg-white p-[14mm] text-[12px] text-on-surface shadow-sm print:m-0 print:min-h-0 print:max-w-none print:p-0 print:shadow-none">
          <header className="flex items-start justify-between border-b border-outline-variant pb-4">
            <div>
              <BrandMark />
              <div className="mt-1 text-outline">{order.branchName}</div>
            </div>
            <div className="text-right">
              <h1 className="font-serif text-[22px]">
                {order.summary.status === 'Quote' ? 'Quotation' : 'Order summary'}
              </h1>
              <div className="tnum font-semibold">{order.summary.number}</div>
              <div className="text-outline">Date {dateOnly(order.summary.createdAt)}</div>
              {order.summary.validUntil && (
                <div className="font-medium">Valid until {dateOnly(order.summary.validUntil)}</div>
              )}
            </div>
          </header>

          <section className="grid grid-cols-2 gap-6 py-4">
            <div>
              <div className="text-[10px] font-semibold text-outline">Prepared for</div>
              <div className="text-[14px] font-semibold">{order.summary.customer.name}</div>
              <div className="text-outline">
                {order.summary.customer.group}
                {order.summary.customer.tradeDiscountPercent > 0
                  ? ` • Trade tier ${order.summary.customer.tradeDiscountPercent}%`
                  : ''}
              </div>
            </div>
            <div className="text-right">
              <div className="text-[10px] font-semibold text-outline">Prepared by</div>
              <div className="text-[14px] font-semibold">{order.summary.associateName}</div>
            </div>
          </section>

          <table className="w-full border-collapse">
            <thead>
              <tr className="border-y border-outline-variant text-left text-[10px] text-outline">
                <th className="w-[22mm] py-2 pr-2"></th>
                <th className="py-2 pr-2">SKU</th>
                <th className="py-2 pr-2">Fixture</th>
                <th className="py-2 pr-2">Details</th>
                <th className="py-2 pr-2 text-right">Qty</th>
                <th className="py-2 pr-2 text-right">Unit</th>
                <th className="py-2 text-right">Total</th>
              </tr>
            </thead>
            <tbody>
              {order.lines.map((line) => (
                <tr key={line.id} className="border-b border-surface-container align-top break-inside-avoid">
                  <td className="py-2 pr-2">
                    {line.imageUrl && <img src={assetUrl(line.imageUrl)} alt="" className="h-[18mm] w-[18mm] rounded object-cover" />}
                  </td>
                  <td className="py-2 pr-2 text-outline">{line.sku}</td>
                  <td className="py-2 pr-2 font-medium">{line.name}</td>
                  <td className="py-2 pr-2 text-outline">{line.details}</td>
                  <td className="tnum py-2 pr-2 text-right">{line.quantity}</td>
                  <td className="tnum py-2 pr-2 text-right">{formatMoney(line.unitPrice)}</td>
                  <td className="tnum py-2 text-right font-medium">{formatMoney(line.lineTotal)}</td>
                </tr>
              ))}
            </tbody>
          </table>

          <dl className="tnum mt-4 ml-auto w-[70mm] space-y-1 break-inside-avoid">
            <div className="flex justify-between">
              <dt className="text-outline">Subtotal</dt>
              <dd>{formatMoney(order.summary.money.subtotal)}</dd>
            </div>
            {order.promotions.map((p) => (
              <div key={p.name} className="flex justify-between">
                <dt className="text-outline">{p.name}</dt>
                <dd>−{formatMoney(p.saving)}</dd>
              </div>
            ))}
            {order.summary.money.discount - order.summary.money.promoDiscount > 0 && (
              <div className="flex justify-between">
                <dt className="text-outline">Trade discount ({order.summary.customer.tradeDiscountPercent}%)</dt>
                <dd>−{formatMoney(order.summary.money.discount - order.summary.money.promoDiscount)}</dd>
              </div>
            )}
            <div className="flex justify-between border-t border-outline-variant pt-1 text-[15px] font-bold">
              <dt>Total</dt>
              <dd>{formatMoney(order.summary.money.total)}</dd>
            </div>
            <div className="flex justify-between text-outline">
              <dt>{taxCaption(settings, order.summary.money.taxIncluded)}</dt>
              <dd>{formatMoney(order.summary.money.tax)}</dd>
            </div>
          </dl>

          <footer className="mt-8 border-t border-outline-variant pt-3 text-[11px] text-outline break-inside-avoid">
            {`Prices ${settings.pricesIncludeTax ? 'include' : 'exclude'} ${settings.taxLabel}. This quotation is valid until the date shown.`}
            <NotValidForInputTax className="text-outline" />
          </footer>
        </article>
      )}
    </div>
  );
}
