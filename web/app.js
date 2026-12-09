const $ = selector => document.querySelector(selector);
const screen = $('#screen');
const dialog = $('#dialog');
const model = { state: null, view: 'register', cart: new Map(), fuelId: null, term: '', category: 'All' };
const pesos = new Intl.NumberFormat('en-PH', { style: 'currency', currency: 'PHP' });
const dateTime = new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Manila' });
const money = cents => pesos.format(cents / 100);
const liters = ml => (ml / 1000).toLocaleString('en-PH', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
const decimal = (value, places) => (value / 10 ** places).toFixed(places);
const when = time => dateTime.format(new Date(time));
const number = id => `TX-${String(id).padStart(5, '0')}`;
const escapeHtml = value => String(value).replace(/[&<>"']/g, char => ({
  '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
}[char]));

async function api(path, input) {
  const options = input === undefined ? {} : {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input)
  };
  let response;
  try {
    response = await fetch(path, { ...options, signal: AbortSignal.timeout(8000) });
  } catch {
    setConnection(false);
    throw new Error('Station connection interrupted. Retry this same action after reconnecting.');
  }
  const data = await response.json();
  setConnection(true);
  if (!response.ok) throw new Error(data.error);
  return data;
}

function setConnection(connected) {
  const indicator = $('#connection');
  indicator.classList.toggle('online', connected);
  indicator.innerHTML = connected ? '<i></i> Station online' : '<i></i> Disconnected';
}

function notice(message = '', error = false) {
  const banner = $('#notice');
  banner.hidden = !message;
  banner.className = error ? 'notice error' : 'notice';
  banner.textContent = message;
}

async function reload() {
  model.state = await api('/api/state');
  if (!model.state.deliveries.some(delivery => delivery.id === model.fuelId)) model.fuelId = null;
  render();
}

function render() {
  const shift = model.state.shift;
  const action = $('#shift-action');
  action.disabled = false;
  action.dataset.action = shift ? 'close-shift' : 'open-shift';
  action.textContent = shift ? 'Close shift' : 'Open shift';
  for (const button of document.querySelectorAll('[data-view]')) {
    if (button.dataset.view === model.view) button.setAttribute('aria-current', 'page');
    else button.removeAttribute('aria-current');
  }
  if (model.view === 'register') {
    screen.innerHTML = register();
    renderProducts();
    renderCart();
  }
  if (model.view === 'transactions') screen.innerHTML = transactions();
  if (model.view === 'shift') screen.innerHTML = shiftPage();
}

function heading(title, detail) {
  return `<div class="page-heading"><div><h1>${title}</h1><p>${detail}</p></div></div>`;
}

function register() {
  const { nozzles, shift, deliveries } = model.state;
  const categories = ['All', ...new Set(model.state.products.map(product => product.category))];
  return `
    ${heading('Station register', shift ? `Shift ${shift.id} opened ${when(shift.opened)}` : 'Open a shift to record fuel and take payments.')}
    <div class="register">
      <div class="station-column">
        <section class="panel" aria-labelledby="pump-title">
          <div class="section-heading"><h2 id="pump-title">Fuel pumps</h2><span class="badge">Manual entry</span></div>
          <div class="pump-grid">
            ${nozzles.map(nozzle => `
              <button type="button" class="pump" data-action="record" data-id="${nozzle.id}" ${shift ? '' : 'disabled'}>
                <span class="pump-top"><span class="pump-mark" aria-hidden="true"><i class="pump-glyph"></i></span><strong>${escapeHtml(nozzle.position)}</strong></span>
                <span class="fuel-grade">${escapeHtml(nozzle.grade)}</span>
                <span class="pump-price">${money(nozzle.price)} <small>/ L</small></span>
              </button>`).join('')}
          </div>
        </section>
        <section class="panel" aria-labelledby="queue-title">
          <div class="section-heading">
            <h2 id="queue-title">Unpaid fuel</h2>
            <span class="badge ${deliveries.length ? 'pending' : ''}">${deliveries.length} pending</span>
          </div>
          ${deliveries.length ? `<div class="queue-list">${deliveries.map(delivery => `
            <div class="queue-row">
              <div><strong>${escapeHtml(delivery.position)} · ${escapeHtml(delivery.grade)}</strong><p>Delivery #${delivery.id} · Shift ${delivery.shiftId}</p></div>
              <span class="volume numeric">${liters(delivery.volume)} L</span>
              <strong class="numeric">${money(delivery.total)}</strong>
              <button type="button" class="button secondary small" data-action="add-fuel" data-id="${delivery.id}"
                ${!shift || delivery.id === model.fuelId ? 'disabled' : ''}>${delivery.id === model.fuelId ? 'In sale' : 'Add to sale'}</button>
            </div>`).join('')}</div>` : '<p class="empty-queue">Select a pump to record a completed delivery.</p>'}
        </section>
        <section class="panel" aria-labelledby="products-title">
          <div class="section-heading"><h2 id="products-title">Merchandise</h2></div>
          <div class="catalog-tools">
            <input type="search" id="search" value="${escapeHtml(model.term)}" placeholder="Search merchandise" aria-label="Search merchandise">
            <form id="scan"><input name="code" placeholder="Scan barcode" aria-label="Scan barcode" ${shift ? '' : 'disabled'}></form>
          </div>
          <div class="categories" aria-label="Merchandise categories">
            ${categories.map(category => `<button type="button" class="chip" data-action="category"
              data-category="${escapeHtml(category)}" aria-pressed="${category === model.category}">${escapeHtml(category)}</button>`).join('')}
          </div>
          <div id="products" class="products"></div>
        </section>
      </div>
      <aside id="cart" class="panel cart" aria-label="Current sale"></aside>
    </div>`;
}

function renderProducts() {
  const term = model.term.trim().toLowerCase();
  const products = model.state.products.filter(product =>
    (model.category === 'All' || model.category === product.category)
    && `${product.name} ${product.code}`.toLowerCase().includes(term));
  $('#products').innerHTML = products.map(product => `
    <button type="button" class="product" data-action="add-product" data-id="${product.id}" ${model.state.shift ? '' : 'disabled'}>
      <strong>${escapeHtml(product.name)}</strong><span class="money">${money(product.price)}</span>
      <span class="code">${escapeHtml(product.code)}</span><span class="plus" aria-hidden="true">+</span>
    </button>`).join('') || '<p class="muted">No matching products.</p>';
}

function cartDetails() {
  const fuel = model.state.deliveries.find(delivery => delivery.id === model.fuelId);
  const items = model.state.products.filter(product => model.cart.has(product.id))
    .map(product => ({ ...product, quantity: model.cart.get(product.id) }));
  const merchandise = items.reduce((sum, item) => sum + item.quantity * item.price, 0);
  return { fuel, items, merchandise, total: merchandise + (fuel?.total ?? 0) };
}

function renderCart() {
  const { fuel, items, merchandise, total } = cartDetails();
  const count = items.reduce((sum, item) => sum + item.quantity, fuel ? 1 : 0);
  const rows = [
    fuel ? `<div class="cart-line">
      <div><strong>${escapeHtml(fuel.grade)} · ${escapeHtml(fuel.position)}</strong><p>${liters(fuel.volume)} L × ${money(fuel.price)}/L</p>
        <button type="button" class="text-button" data-action="remove-fuel">Remove fuel</button></div>
      <strong class="numeric">${money(fuel.total)}</strong>
    </div>` : '',
    ...items.map(item => `<div class="cart-line">
      <div><strong>${escapeHtml(item.name)}</strong><p>${money(item.price)} each</p>
        <div class="line-controls"><button type="button" data-action="remove-product" data-id="${item.id}" aria-label="Remove one ${escapeHtml(item.name)}">−</button>
        <span>${item.quantity}</span><button type="button" data-action="add-product" data-id="${item.id}" aria-label="Add one ${escapeHtml(item.name)}">+</button></div></div>
      <strong class="numeric">${money(item.quantity * item.price)}</strong>
    </div>`)
  ].join('');
  $('#cart').innerHTML = `
    <div class="cart-header"><div class="section-heading"><h2>Current sale</h2><span class="badge">${count} ${count === 1 ? 'item' : 'items'}</span></div></div>
    <div class="cart-lines">${rows || '<div class="cart-empty"><span aria-hidden="true">⊕</span><strong>Start a sale</strong><p>Add unpaid fuel or scan merchandise.</p></div>'}</div>
    <div class="cart-footer numeric">
      <div class="totals-row"><span>Fuel</span><span>${money(fuel?.total ?? 0)}</span></div>
      <div class="totals-row"><span>Merchandise</span><span>${money(merchandise)}</span></div>
      <div class="totals-row grand"><span>Amount due</span><strong>${money(total)}</strong></div>
      <button type="button" class="button primary" data-action="pay" ${!model.state.shift || !total ? 'disabled' : ''}>Take payment</button>
    </div>`;
}

function transactions() {
  const sales = model.state.sales;
  return heading('Transactions', 'Review recent payments and reprint transaction slips.') + `
    <section class="panel">
      ${sales.length ? `<div class="table-wrap"><table>
        <thead><tr><th>Transaction</th><th>Date and time</th><th>Shift</th><th>Tender</th><th>Total</th><th>Slip</th></tr></thead>
        <tbody>${sales.map(sale => `<tr>
          <td><strong>${number(sale.id)}</strong></td><td>${when(sale.at)}</td><td>${sale.shiftId}</td>
          <td>${escapeHtml(sale.method)}</td><td class="numeric">${money(sale.total)}</td>
          <td><button type="button" class="button secondary small" data-action="receipt" data-id="${sale.id}">View</button></td>
        </tr>`).join('')}</tbody>
      </table></div>` : '<p class="muted">There are no completed transactions.</p>'}
    </section>`;
}

function shiftPage() {
  const { shift, lastShift } = model.state;
  const reports = [shift, lastShift].filter(Boolean);
  return heading('Shift report', 'Review cash totals and fuel meter reconciliation.') + `
    <div class="reports">${reports.map(report => `
      <section class="panel">
        <div class="section-heading"><h2>Shift ${report.id}</h2><span class="badge">${report.closed ? 'Closed' : 'Open'}</span></div>
        <div class="report-cards numeric">
          ${[['Sales', report.sales.total], ['Expected cash', report.expectedCash], ['Card', report.sales.card],
            ['E-wallet', report.sales.wallet], ...(report.closed ? [['Counted cash', report.countedCash], ['Cash variance', report.countedCash - report.expectedCash]] : [])]
    .map(([label, value]) => `<div><span>${label}</span><strong>${money(value)}</strong></div>`).join('')}
        </div>
        <div class="table-wrap"><table class="numeric">
          <thead><tr><th>Pump</th><th>Opening (L)</th><th>Closing (L)</th><th>Recorded (L)</th><th>Variance (L)</th><th>${report.closed ? 'Unpaid at close' : 'Unpaid'}</th></tr></thead>
          <tbody>${report.meters.map(meter => `<tr>
            <td>${escapeHtml(meter.position)} · ${escapeHtml(meter.grade)}</td><td>${liters(meter.opening)}</td>
            <td>${meter.closing == null ? '—' : liters(meter.closing)}</td><td>${liters(meter.recorded)}</td>
            <td>${meter.closing == null ? '—' : liters(meter.closing - meter.opening - meter.recorded)}</td><td>${meter.unpaid}</td>
          </tr>`).join('')}</tbody>
        </table></div>
        ${report.note ? `<p class="hint">Shift note · ${escapeHtml(report.note)}</p>` : ''}
      </section>`).join('') || '<p class="muted">Open your first shift to start tracking cash and meter totals.</p>'}</div>`;
}

function formDialog(title, detail, fields, submit, onSubmit) {
  dialog.innerHTML = `<h2 id="dialog-title">${title}</h2><p class="muted">${detail}</p>
    <form>${fields}
      <p class="dialog-error" role="alert" hidden></p>
      <div class="dialog-actions"><button type="button" class="button secondary" data-action="cancel">Cancel</button>
        <button type="submit" class="button primary">${submit}</button></div>
    </form>`;
  const form = dialog.querySelector('form');
  form.addEventListener('submit', async event => {
    event.preventDefault();
    const error = form.querySelector('.dialog-error');
    error.hidden = true;
    const data = new FormData(form);
    const controls = Array.from(form.elements).filter(control => !control.disabled);
    controls.forEach(control => { control.disabled = true; });
    dialog.dataset.busy = 'true';
    try {
      await onSubmit(data);
    } catch (caught) {
      error.textContent = caught.message;
      error.hidden = false;
    } finally {
      controls.forEach(control => { control.disabled = false; });
      delete dialog.dataset.busy;
    }
  });
  dialog.showModal();
  return form;
}

dialog.addEventListener('cancel', event => {
  if (dialog.dataset.busy) event.preventDefault();
});

function meterDialog(closing) {
  const { nozzles, shift, lastShift } = model.state;
  if (closing && !shift) return;
  const previous = new Map((lastShift?.meters ?? []).map(meter => [meter.nozzleId, meter.closing]));
  const fields = `
    <label>${closing ? 'Counted cash' : 'Opening cash'} (PHP)
      <input name="cash" required inputmode="decimal" placeholder="0.00" autofocus>
    </label>
    <div class="meter-form">${nozzles.map(nozzle => `
      <label>${escapeHtml(nozzle.position)} meter (L)
        <input name="meter-${nozzle.id}" required inputmode="decimal" placeholder="0.000"
          value="${!closing && previous.has(nozzle.id) ? decimal(previous.get(nozzle.id), 3) : ''}">
      </label>`).join('')}</div>
    ${closing ? '<label>Shift note <textarea name="note" rows="2" maxlength="500"></textarea></label>' : ''}`;
  formDialog(closing ? 'Close shift' : 'Open shift',
    closing ? `Expected cash is ${money(shift.expectedCash)}. Enter the actual count and closing meter readings.`
      : 'Enter the cash float and cumulative opening meter readings.',
    fields, closing ? 'Close shift' : 'Open shift', async data => {
      const meters = Object.fromEntries(nozzles.map(nozzle => [nozzle.id, data.get(`meter-${nozzle.id}`)]));
      await api(closing ? '/api/shifts/close' : '/api/shifts/open',
        { cash: data.get('cash'), meters, shiftId: shift?.id, note: data.get('note') });
      dialog.close();
      if (closing) model.view = 'shift';
      notice(closing ? 'Shift closed.' : 'Shift opened.');
      await reload();
    });
}

function recordDialog(nozzleId) {
  const nozzle = model.state.nozzles.find(row => row.id === nozzleId);
  const shiftId = model.state.shift.id;
  const key = crypto.randomUUID();
  formDialog('Record completed fuel', `${escapeHtml(nozzle.position)} · ${escapeHtml(nozzle.grade)} · ${money(nozzle.price)}/L`,
    `<label>Dispensed liters<input name="liters" inputmode="decimal" required placeholder="0.000" autofocus></label>
     <label>Dispenser amount (PHP)<input name="amount" inputmode="decimal" required placeholder="0.00"></label>
     <p class="hint">Copy both values from the dispenser display.</p>`,
    'Record fuel', async data => {
      const delivery = await api('/api/deliveries', {
        nozzleId, shiftId, requestId: key, liters: data.get('liters'), amount: data.get('amount')
      });
      dialog.close();
      if (model.fuelId === null && delivery.saleId === null) model.fuelId = delivery.id;
      notice(`${nozzle.position} delivery recorded.`);
      await reload();
    });
}

function paymentDialog() {
  const { fuel, items, total } = cartDetails();
  const shiftId = model.state.shift.id;
  const key = crypto.randomUUID();
  const form = formDialog('Take payment', `Amount due is ${money(total)}.`, `
    <label>Payment method<select name="method"><option>Cash</option><option>Card</option><option>E-wallet</option></select></label>
    <label id="cash-field">Cash received (PHP)<input name="cash" inputmode="decimal" value="${decimal(total, 2)}" required></label>
    <label id="reference-field" hidden>External terminal reference<input name="reference" maxlength="100" disabled></label>
    <p id="payment-hint" class="hint">Enter the actual cash received to calculate change.</p>`,
  'Complete sale', async data => {
    const sale = await api('/api/sales', {
      requestId: key, shiftId, fuelId: fuel?.id, items: items.map(({ id, quantity }) => ({ id, quantity })),
      method: data.get('method'), cash: data.get('cash'), reference: data.get('reference')
    });
    dialog.close();
    model.cart.clear();
    model.fuelId = null;
    showReceipt(sale);
    notice(`Sale ${number(sale.id)} completed.`);
    await reload();
  });
  form.elements.method.addEventListener('change', () => {
    const cash = form.elements.method.value === 'Cash';
    $('#cash-field').hidden = !cash;
    $('#reference-field').hidden = cash;
    form.elements.cash.disabled = !cash;
    form.elements.reference.disabled = cash;
    form.elements.reference.required = !cash;
    $('#payment-hint').textContent = cash ? 'Enter the actual cash received to calculate change.'
      : 'Complete payment on the external terminal and enter its approved reference.';
  });
}

function showReceipt(sale) {
  const fuel = sale.fuel;
  const body = `<div class="receipt-title"><h2 id="dialog-title">Transaction ${number(sale.id)}</h2>
      <p class="hint">Gas Station POS · Demo transaction slip</p></div>
    <div class="receipt-details">
      <p>${when(sale.at)} · Shift ${sale.shiftId}</p>
      <p>${escapeHtml(sale.method)}${sale.reference ? ` · ${escapeHtml(sale.reference)}` : ''}</p>
    </div>
    <table><thead><tr><th>Item</th><th>Quantity</th><th>Amount</th></tr></thead><tbody>
      ${fuel ? `<tr><td>${escapeHtml(fuel.grade)} · ${escapeHtml(fuel.position)}<br><span class="hint">${money(fuel.price)}/L</span></td>
        <td>${liters(fuel.volume)} L</td><td>${money(fuel.total)}</td></tr>` : ''}
      ${sale.items.map(item => `<tr><td>${escapeHtml(item.name)}</td><td>${item.quantity}</td><td>${money(item.price * item.quantity)}</td></tr>`).join('')}
    </tbody></table>
    <p class="receipt-total numeric">Total · ${money(sale.total)}</p>
    ${sale.method === 'Cash' ? `<p class="hint">Received ${money(sale.received)} · Change ${money(sale.received - sale.total)}</p>` : ''}`;
  $('#print-area').innerHTML = body.replace(' id="dialog-title"', '');
  dialog.innerHTML = body + `<div class="dialog-actions">
    <button type="button" class="button secondary" data-action="print">Print slip</button>
    <button type="button" class="button primary" data-action="cancel">Done</button></div>`;
  dialog.showModal();
}

function changeProduct(id, delta) {
  const quantity = Math.min(99, (model.cart.get(id) ?? 0) + delta);
  if (quantity > 0) model.cart.set(id, quantity);
  else model.cart.delete(id);
  renderCart();
}

document.addEventListener('input', event => {
  if (event.target.id === 'search') {
    model.term = event.target.value;
    renderProducts();
  }
});

document.addEventListener('submit', event => {
  if (event.target.id !== 'scan') return;
  event.preventDefault();
  const field = event.target.elements.code;
  const product = model.state.products.find(row => row.code === field.value.trim());
  if (!product) return notice('Barcode not found in the merchandise catalog.', true);
  changeProduct(product.id, 1);
  notice();
  field.value = '';
});

const actions = {
  'open-shift': () => meterDialog(false),
  'close-shift': () => meterDialog(true),
  record: (_, id) => recordDialog(id),
  'add-fuel': (_, id) => {
    if (model.fuelId !== null) return notice('Remove the current fuel line before adding another delivery.', true);
    model.fuelId = id;
    notice();
    render();
  },
  'remove-fuel': () => { model.fuelId = null; render(); },
  'add-product': (_, id) => changeProduct(id, 1),
  'remove-product': (_, id) => changeProduct(id, -1),
  category: button => {
    model.category = button.dataset.category;
    for (const chip of document.querySelectorAll('[data-action="category"]')) {
      chip.setAttribute('aria-pressed', String(chip === button));
    }
    renderProducts();
  },
  pay: () => paymentDialog(),
  receipt: async (_, id) => showReceipt(await api(`/api/sales/${id}`)),
  print: () => window.print(),
  cancel: () => { if (!dialog.dataset.busy) dialog.close(); },
  refresh: () => reload()
};

document.addEventListener('click', async event => {
  const button = event.target.closest('button');
  if (!button) return;
  try {
    if (button.dataset.view) {
      model.view = button.dataset.view;
      notice();
      await reload();
    }
    const action = actions[button.dataset.action];
    if (action) await action(button, Number(button.dataset.id));
  } catch (error) {
    notice(error.message, true);
  }
});

reload().catch(error => {
  notice(error.message, true);
  screen.innerHTML = '<button type="button" class="button secondary" data-action="refresh">Try again</button>';
});
