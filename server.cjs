const { createServer } = require('node:http');
const { mkdirSync, readFileSync } = require('node:fs');
const { dirname, join, resolve } = require('node:path');
const { DatabaseSync } = require('node:sqlite');

const databasePath = process.env.GASPOS_DATABASE || join(__dirname, 'data', 'station.sqlite');
if (databasePath !== ':memory:') mkdirSync(dirname(resolve(databasePath)), { recursive: true });
const db = new DatabaseSync(databasePath);

db.exec(`
  PRAGMA foreign_keys = ON;
  PRAGMA journal_mode = WAL;
  PRAGMA busy_timeout = 5000;
  CREATE TABLE IF NOT EXISTS nozzles (
    id INTEGER PRIMARY KEY, position TEXT NOT NULL, grade TEXT NOT NULL,
    price INTEGER NOT NULL CHECK(price > 0)
  ) STRICT;
  CREATE TABLE IF NOT EXISTS products (
    id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE, name TEXT NOT NULL,
    category TEXT NOT NULL, price INTEGER NOT NULL CHECK(price > 0)
  ) STRICT;
  CREATE TABLE IF NOT EXISTS shifts (
    id INTEGER PRIMARY KEY, opened TEXT NOT NULL, closed TEXT,
    openingCash INTEGER NOT NULL, countedCash INTEGER, note TEXT
  ) STRICT;
  CREATE UNIQUE INDEX IF NOT EXISTS one_open_shift ON shifts((1)) WHERE closed IS NULL;
  CREATE TABLE IF NOT EXISTS meters (
    shiftId INTEGER NOT NULL REFERENCES shifts(id), nozzleId INTEGER NOT NULL REFERENCES nozzles(id),
    opening INTEGER NOT NULL, closing INTEGER, unpaidAtClose INTEGER, PRIMARY KEY (shiftId, nozzleId)
  ) STRICT;
  CREATE TABLE IF NOT EXISTS sales (
    id INTEGER PRIMARY KEY, requestId TEXT NOT NULL UNIQUE, shiftId INTEGER NOT NULL REFERENCES shifts(id),
    at TEXT NOT NULL, method TEXT NOT NULL, reference TEXT, total INTEGER NOT NULL,
    received INTEGER NOT NULL
  ) STRICT;
  CREATE TABLE IF NOT EXISTS deliveries (
    id INTEGER PRIMARY KEY, requestId TEXT NOT NULL UNIQUE, shiftId INTEGER NOT NULL REFERENCES shifts(id),
    nozzleId INTEGER NOT NULL REFERENCES nozzles(id), at TEXT NOT NULL, volume INTEGER NOT NULL,
    price INTEGER NOT NULL, total INTEGER NOT NULL, saleId INTEGER REFERENCES sales(id) UNIQUE
  ) STRICT;
  CREATE TABLE IF NOT EXISTS sale_items (
    saleId INTEGER NOT NULL REFERENCES sales(id), productId INTEGER NOT NULL REFERENCES products(id),
    name TEXT NOT NULL, price INTEGER NOT NULL, quantity INTEGER NOT NULL,
    PRIMARY KEY (saleId, productId)
  ) STRICT;
  INSERT OR IGNORE INTO nozzles VALUES
    (1, 'Pump 01', 'Diesel', 6000), (2, 'Pump 02', 'Regular 91', 6350),
    (3, 'Pump 03', 'Premium 95', 6675), (4, 'Pump 04', 'Diesel', 6000);
  INSERT OR IGNORE INTO products VALUES
    (1, '48001', 'Bottled Water', 'Drinks', 2500), (2, '48002', 'Iced Coffee', 'Drinks', 5500),
    (3, '48003', 'Potato Chips', 'Snacks', 4500), (4, '48004', 'Chocolate Bar', 'Snacks', 3500),
    (5, '48005', 'Windshield Wash', 'Auto care', 12500), (6, '48006', 'Microfiber Cloth', 'Auto care', 8900);
`);

const all = (sql, ...args) => db.prepare(sql).all(...args);
const get = (sql, ...args) => db.prepare(sql).get(...args);
const run = (sql, ...args) => db.prepare(sql).run(...args);
const now = () => new Date().toISOString();
const nozzles = () => all('SELECT * FROM nozzles ORDER BY id');
const currentShift = () => get('SELECT * FROM shifts WHERE closed IS NULL');

function fail(message, status = 400) {
  throw Object.assign(new Error(message), { status });
}

function transaction(work) {
  db.exec('BEGIN IMMEDIATE');
  try {
    const result = work();
    db.exec('COMMIT');
    return result;
  } catch (error) {
    db.exec('ROLLBACK');
    throw error;
  }
}

function requireShift(shiftId) {
  const shift = currentShift();
  if (!shift || shift.id !== shiftId) fail('The active shift changed. Refresh and try again.', 409);
  return shift;
}

function scaled(value, places, label) {
  const pattern = new RegExp(`^\\d{1,9}(?:\\.\\d{1,${places}})?$`);
  if (typeof value !== 'string' || !pattern.test(value.trim())) {
    fail(`Enter ${label} with up to ${places} decimal places.`);
  }
  const [whole, fraction = ''] = value.trim().split('.');
  return Number(whole) * 10 ** places + Number(fraction.padEnd(places, '0'));
}

function requestId(value) {
  if (typeof value !== 'string' || !/^[a-zA-Z0-9-]{8,64}$/.test(value)) fail('Invalid request reference.');
  return value;
}

function shortText(value, max, label) {
  if (typeof value !== 'string' || value.length > max) fail(`Enter ${label} with at most ${max} characters.`);
  return value.trim();
}

function meterInput(readings) {
  if (!readings || typeof readings !== 'object' || Array.isArray(readings)) fail('Enter all meter readings.');
  return nozzles().map(nozzle => ({
    id: nozzle.id,
    value: scaled(readings[nozzle.id], 3, `${nozzle.position} reading`)
  }));
}

function shiftReport(shift) {
  const sales = get(`
    SELECT COUNT(*) AS count, COALESCE(SUM(total), 0) AS total,
           COALESCE(SUM(CASE WHEN method = 'Cash' THEN total ELSE 0 END), 0) AS cash,
           COALESCE(SUM(CASE WHEN method = 'Card' THEN total ELSE 0 END), 0) AS card,
           COALESCE(SUM(CASE WHEN method = 'E-wallet' THEN total ELSE 0 END), 0) AS wallet
    FROM sales WHERE shiftId = ?
  `, shift.id);
  const meters = all(`
    SELECT m.*, n.position, n.grade, COALESCE(SUM(d.volume), 0) AS recorded,
           COALESCE(m.unpaidAtClose, COUNT(CASE WHEN d.saleId IS NULL THEN d.id END)) AS unpaid
    FROM meters m JOIN nozzles n ON n.id = m.nozzleId
    LEFT JOIN deliveries d ON d.nozzleId = m.nozzleId AND d.shiftId = m.shiftId
    WHERE m.shiftId = ? GROUP BY m.nozzleId ORDER BY m.nozzleId
  `, shift.id);
  const expectedCash = shift.openingCash + sales.cash;
  return { ...shift, sales, meters, expectedCash };
}

function openShift(input) {
  const openingCash = scaled(input.cash, 2, 'opening cash');
  const meters = meterInput(input.meters);
  return transaction(() => {
    if (currentShift()) fail('A shift is already open.', 409);
    const { lastInsertRowid: id } = run('INSERT INTO shifts (opened, openingCash) VALUES (?, ?)', now(), openingCash);
    for (const meter of meters) {
      run('INSERT INTO meters (shiftId, nozzleId, opening) VALUES (?, ?, ?)', id, meter.id, meter.value);
    }
    return shiftReport(currentShift());
  });
}

function closeShift(input) {
  const countedCash = scaled(input.cash, 2, 'counted cash');
  const meters = meterInput(input.meters);
  const note = shortText(input.note ?? '', 500, 'a shift note');
  return transaction(() => {
    const shift = requireShift(input.shiftId);
    const report = shiftReport(shift);
    for (const meter of meters) {
      const row = report.meters.find(current => current.nozzleId === meter.id);
      if (meter.value < row.opening) fail('A closing meter reading cannot be below its opening reading.');
      run('UPDATE meters SET closing = ?, unpaidAtClose = ? WHERE shiftId = ? AND nozzleId = ?',
        meter.value, row.unpaid, shift.id, meter.id);
    }
    run('UPDATE shifts SET closed = ?, countedCash = ?, note = ? WHERE id = ?', now(), countedCash, note, shift.id);
    return shiftReport(get('SELECT * FROM shifts WHERE id = ?', shift.id));
  });
}

function recordDelivery(input) {
  const key = requestId(input.requestId);
  const volume = scaled(input.liters, 3, 'dispensed liters');
  const total = scaled(input.amount, 2, 'the dispenser amount');
  if (volume <= 0 || volume > 1_000_000 || total <= 0) fail('Enter a valid positive fuel volume and amount.');
  return transaction(() => {
    const previous = get('SELECT * FROM deliveries WHERE requestId = ?', key);
    if (previous) {
      if (previous.nozzleId !== input.nozzleId || previous.volume !== volume || previous.total !== total
          || previous.shiftId !== input.shiftId) fail('That delivery reference already has different details.', 409);
      return previous;
    }
    const shift = requireShift(input.shiftId);
    if (!Number.isSafeInteger(input.nozzleId)) fail('Select a pump.');
    const nozzle = get('SELECT * FROM nozzles WHERE id = ?', input.nozzleId);
    if (!nozzle) fail('Select a pump.');
    const calculated = Math.floor((volume * nozzle.price + 500) / 1000);
    if (Math.abs(total - calculated) > 1) fail('The dispenser amount differs from liters × pump price. Check the readings.');
    const { lastInsertRowid: id } = run(`
      INSERT INTO deliveries (requestId, shiftId, nozzleId, at, volume, price, total)
      VALUES (?, ?, ?, ?, ?, ?, ?)
    `, key, shift.id, nozzle.id, now(), volume, nozzle.price, total);
    return get('SELECT * FROM deliveries WHERE id = ?', id);
  });
}

function receipt(id) {
  const sale = get('SELECT * FROM sales WHERE id = ?', id);
  if (!sale) fail('Transaction not found.', 404);
  const fuel = get(`
    SELECT d.*, n.position, n.grade FROM deliveries d JOIN nozzles n ON n.id = d.nozzleId
    WHERE d.saleId = ?
  `, id);
  return { ...sale, fuel, items: all('SELECT * FROM sale_items WHERE saleId = ? ORDER BY productId', id) };
}

function checkout(input) {
  const key = requestId(input.requestId);
  const methods = ['Cash', 'Card', 'E-wallet'];
  if (!methods.includes(input.method)) fail('Select a payment method.');
  const reference = shortText(input.reference ?? '', 100, 'a payment reference');
  if (input.method !== 'Cash' && !reference) fail('Enter the external terminal payment reference.');
  const cash = input.method === 'Cash' ? scaled(input.cash, 2, 'cash received') : null;
  if (!Array.isArray(input.items) || input.items.length > 100) fail('Invalid merchandise cart.');
  if (input.fuelId != null && !Number.isSafeInteger(input.fuelId)) fail('Invalid fuel delivery.');
  const quantities = new Map();
  for (const item of input.items) {
    if (!item || !Number.isSafeInteger(item.id) || !Number.isSafeInteger(item.quantity)
        || item.quantity < 1 || item.quantity > 99 || quantities.has(item.id)) fail('Invalid merchandise quantity.');
    quantities.set(item.id, item.quantity);
  }
  return transaction(() => {
    const previous = get('SELECT id FROM sales WHERE requestId = ?', key);
    if (previous) {
      const sale = receipt(previous.id);
      const sameItems = sale.items.length === quantities.size
        && sale.items.every(item => quantities.get(item.productId) === item.quantity);
      if (!sameItems || (sale.fuel?.id ?? null) !== (input.fuelId ?? null) || sale.shiftId !== input.shiftId
          || sale.method !== input.method || sale.reference !== reference || (cash !== null && sale.received !== cash)) {
        fail('That payment reference already has different details.', 409);
      }
      return sale;
    }
    const shift = requireShift(input.shiftId);
    const items = [...quantities].map(([id, quantity]) => {
      const product = get('SELECT * FROM products WHERE id = ?', id);
      if (!product) fail('A cart product could not be found.');
      return { ...product, quantity };
    });
    const fuel = input.fuelId == null ? null : get('SELECT * FROM deliveries WHERE id = ?', input.fuelId);
    if (input.fuelId != null && (!fuel || fuel.saleId !== null)) fail('This fuel delivery is no longer unpaid.', 409);
    const total = items.reduce((sum, item) => sum + item.price * item.quantity, fuel?.total ?? 0);
    if (total === 0) fail('Add fuel or merchandise to the sale.');
    const received = cash ?? total;
    if (received < total) fail('Cash received is below the amount due.');
    const { lastInsertRowid: id } = run(`
      INSERT INTO sales (requestId, shiftId, at, method, reference, total, received)
      VALUES (?, ?, ?, ?, ?, ?, ?)
    `, key, shift.id, now(), input.method, reference, total, received);
    for (const item of items) {
      run('INSERT INTO sale_items VALUES (?, ?, ?, ?, ?)', id, item.id, item.name, item.price, item.quantity);
    }
    if (fuel) run('UPDATE deliveries SET saleId = ? WHERE id = ?', id, fuel.id);
    return receipt(id);
  });
}

function state() {
  const shift = currentShift();
  const lastShift = get('SELECT * FROM shifts WHERE closed IS NOT NULL ORDER BY id DESC LIMIT 1');
  return {
    nozzles: nozzles(),
    products: all('SELECT * FROM products ORDER BY id'),
    shift: shift ? shiftReport(shift) : null,
    lastShift: lastShift ? shiftReport(lastShift) : null,
    deliveries: all(`
      SELECT d.*, n.position, n.grade FROM deliveries d JOIN nozzles n ON n.id = d.nozzleId
      WHERE d.saleId IS NULL ORDER BY d.id DESC
    `),
    sales: all('SELECT * FROM sales ORDER BY id DESC LIMIT 100')
  };
}

async function readBody(request) {
  let body = '';
  for await (const chunk of request) {
    body += chunk;
    if (body.length > 32_768) fail('Request is too large.', 413);
  }
  let data;
  try { data = JSON.parse(body); } catch { fail('Request data must be JSON.'); }
  if (!data || typeof data !== 'object' || Array.isArray(data)) fail('Invalid request data.');
  return data;
}

const assets = new Map([
  ['/', ['index.html', 'text/html']],
  ['/app.css', ['app.css', 'text/css']],
  ['/app.js', ['app.js', 'text/javascript']]
]);
const actions = new Map([
  ['/api/shifts/open', openShift], ['/api/shifts/close', closeShift],
  ['/api/deliveries', recordDelivery], ['/api/sales', checkout]
]);
const server = createServer(async (request, response) => {
  response.setHeader('Cache-Control', 'no-store');
  response.setHeader('X-Content-Type-Options', 'nosniff');
  response.setHeader('Content-Security-Policy', "default-src 'self'; object-src 'none'; frame-ancestors 'none'");
  function json(status, value) {
    response.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' });
    response.end(JSON.stringify(value));
  }
  try {
    const path = new URL(request.url, 'http://localhost').pathname;
    if (request.method === 'GET') {
      if (path === '/api/state') return json(200, state());
      const salePath = /^\/api\/sales\/(\d{1,12})$/.exec(path);
      if (salePath) return json(200, receipt(Number(salePath[1])));
      const asset = assets.get(path);
      if (asset) {
        response.writeHead(200, { 'Content-Type': `${asset[1]}; charset=utf-8` });
        return response.end(readFileSync(join(__dirname, 'web', asset[0])));
      }
    }
    if (request.method === 'POST' && actions.has(path)) {
      if (request.headers['sec-fetch-site'] === 'cross-site'
          || (request.headers['content-type'] ?? '').split(';')[0] !== 'application/json') {
        fail('Use the station register to submit this request.', 415);
      }
      return json(200, actions.get(path)(await readBody(request)));
    }
    return json(404, { error: 'Page not found.' });
  } catch (error) {
    if (!error.status) console.error(error);
    return json(error.status || 500, { error: error.status ? error.message : 'The station could not complete the request.' });
  }
});

const port = Number(process.env.GASPOS_PORT || 5176);
server.listen(port, '127.0.0.1', () => console.log(`Gas Station POS at http://127.0.0.1:${server.address().port}`));
