import { assetUrl } from '../paths';
import { useNavigate, useParams } from 'react-router-dom';
import { QRCodeSVG } from 'qrcode.react';
import { api } from '../api';
import { useAsync, useOrderEvents } from '../hooks';
import { formatMoney, formatMoneyShort, dayAndTime } from '../format';
import { useOrder } from '../state/order';
import { Icon, Spinner, Banner } from '../components/ui';
import { SubHeader } from '../components/SubHeader';
import { useSettings, taxCaption } from '../state/settings';

export function Confirmation() {
  const { settings } = useSettings();
  const { number = '' } = useParams();
  const navigate = useNavigate();
  const { reset } = useOrder();

  const { data: order, loading, error, refresh } = useAsync(() => api.order(number), number);

  // The counter takes the money while this screen is in the client's hand. When the till
  // settles the ticket, or partly settles it, the screen says so without a reload.
  useOrderEvents((changed) => {
    if (changed === null || changed === number) void refresh();
  });

  const startNew = () => {
    reset();
    navigate('/catalog');
  };

  const settled = order?.balance === 0;

  return (
    <div className="flex min-h-full flex-col bg-surface">
      <SubHeader
        title={settled ? 'Order paid' : 'Order dispatched'}
        subtitle="Showroom Terminal 04"
        onClose={() => navigate('/catalog')}
      />

      <main className="mx-auto w-full max-w-[860px] flex-1 px-6 py-6">
        {loading && <Spinner label="Loading ticket" />}
        {error && <Banner icon="error">{error}</Banner>}

        {order && (
          <div className="flex flex-col gap-4">
            <div className="flex flex-col items-center gap-2 rounded-[20px] bg-white p-8 shadow-tile">
              <div className="animate-pop-in flex h-16 w-16 items-center justify-center rounded-full bg-brand-tint">
                <Icon name="check" className="text-[36px] text-brand" />
              </div>

              <h1 className="font-serif text-[30px] text-on-surface">
                {settled ? 'Paid in full' : 'Order sent to cashier'}
              </h1>
              <p className="max-w-[420px] text-center text-[14px] text-outline">
                {settled
                  ? 'Settled at the billing counter. Present the order number at the release bay.'
                  : 'The order ticket is ready at the billing counter. Present the QR code or the order number.'}
              </p>

              <div className="mt-4 grid w-full grid-cols-2 gap-4">
                <div className="flex flex-col gap-3 rounded-2xl bg-surface-container-low p-5">
                  <div>
                    <div className="text-[11px] font-semibold text-outline">
                      Order reference
                    </div>
                    <div className="tnum text-[26px] font-bold tracking-tight text-on-surface">
                      {order.summary.number}
                    </div>
                  </div>

                  <div className="text-[12px] text-outline">
                    Created {dayAndTime(order.summary.createdAt)}
                    {order.summary.receiptNumber ? ` • Receipt ${order.summary.receiptNumber}` : ''}
                  </div>

                  {order.balance === 0 ? (
                    <div className="inline-flex w-fit items-center gap-1.5 rounded-full bg-brand-tint px-2.5 py-1 text-[11px] font-semibold text-brand">
                      <Icon name="verified" className="text-[14px]" filled />
                      Paid in full • {formatMoney(order.paid)}
                    </div>
                  ) : (
                    <div className="inline-flex w-fit items-center gap-1.5 rounded-full bg-amber-tint px-2.5 py-1 text-[11px] font-semibold text-amber-warn">
                      <Icon name="hourglass_top" className="text-[14px]" />
                      {order.paid > 0 ? `${formatMoney(order.balance)} balance due` : 'Pending payment'}
                    </div>
                  )}
                </div>

                <div className="flex flex-col items-center justify-center gap-3 rounded-2xl bg-surface-container-low p-5">
                  <QRCodeSVG value={order.summary.number} size={132} level="M" bgColor="#f6f3f5" fgColor="#1b1b1d" />
                  <div className="text-center text-[11px] text-outline">
                    Tap code to enlarge for co-viewing
                  </div>
                </div>
              </div>

              <div className="mt-2 flex w-full items-center gap-3 rounded-2xl bg-surface-container-low p-4">
                <Icon name="storefront" className="text-[20px] text-brand" />
                <div className="flex-1">
                  <div className="text-[11px] font-semibold text-outline">
                    Pick-up location
                  </div>
                  <div className="text-[14px] font-medium text-on-surface">{order.pickupPoint}</div>
                </div>
                <Icon name="arrow_forward" className="text-[18px] text-outline" />
              </div>
            </div>

            <div className="rounded-[20px] bg-white p-6 shadow-tile">
              <div className="mb-3 flex items-center justify-between">
                <h2 className="flex items-center gap-2 font-serif text-[19px] text-on-surface">
                  <Icon name="receipt_long" className="text-[20px] text-outline" />
                  Specification items
                </h2>
                <span className="text-[12px] text-outline">
                  {order.summary.itemCount} unit{order.summary.itemCount === 1 ? '' : 's'}
                </span>
              </div>

              <ul className="divide-y divide-surface-container">
                {order.lines.map((line) => (
                  <li key={line.id} className="flex items-center gap-3 py-2.5">
                    <div className="h-12 w-12 flex-shrink-0 overflow-hidden rounded-lg bg-surface-container-low">
                      <img src={assetUrl(line.imageUrl)} alt={line.name} className="h-full w-full object-cover" />
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="truncate text-[14px] font-medium text-on-surface">{line.name}</div>
                      <div className="truncate text-[12px] text-outline">
                        Qty {line.quantity} • {line.details}
                      </div>
                    </div>
                    <span className="tnum text-[14px] font-semibold text-on-surface">{formatMoney(line.lineTotal)}</span>
                  </li>
                ))}
              </ul>

              <div className="mt-3 flex flex-col gap-1.5 border-t border-surface-container pt-3 text-[13px]">
                <div className="flex justify-between text-on-surface-variant">
                  <span>Net merchandise</span>
                  <span className="tnum">{formatMoney(order.summary.money.netMerchandise)}</span>
                </div>
                <div className="flex justify-between text-on-surface-variant">
                  <span>{taxCaption(settings, order.summary.money.taxIncluded)}</span>
                  <span className="tnum">{formatMoney(order.summary.money.tax)}</span>
                </div>
                <div className="mt-1 flex items-baseline justify-between border-t border-surface-container pt-2">
                  <span className="font-serif text-[18px] text-on-surface">
                    {order.balance === 0 ? 'Total paid' : 'Total payable'}
                  </span>
                  <span className="tnum text-[22px] font-bold text-on-surface">
                    {formatMoney(order.summary.money.total)}
                  </span>
                </div>
              </div>
            </div>

            <div className="flex items-center justify-between gap-3">
              <span className="flex items-center gap-1.5 text-[12px] text-outline">
                <Icon name="verified" className="text-[16px]" />
                {order.balance === 0
                  ? 'Paid at the counter • collect at the release bay'
                  : 'Inventory reserved for 45 minutes on counter hold'}
              </span>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={() => navigate(`/orders/${order.summary.number}`)}
                  className="flex h-[52px] items-center gap-1.5 rounded-xl bg-surface-container px-5 text-[14px] font-medium text-on-surface"
                >
                  <Icon name="visibility" className="text-[18px] text-outline" />
                  View order
                </button>
                <button
                  type="button"
                  onClick={startNew}
                  className="flex h-[52px] items-center gap-1.5 rounded-xl bg-brand px-5 text-[14px] font-semibold text-white shadow-action hover:bg-brand-dark"
                >
                  <Icon name="add_circle" className="text-[18px]" />
                  Start new order
                </button>
              </div>
            </div>

            <p className="text-center text-[12px] text-outline">
              {order.branchName} • {formatMoneyShort(order.summary.money.total)} • {order.summary.associateName}
            </p>
          </div>
        )}
      </main>
    </div>
  );
}
