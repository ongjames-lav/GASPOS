import { useState } from 'react';
import type { ReactNode } from 'react';
import { NavLink, Navigate, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAuth } from '../state/auth';
import { useAsync } from '../hooks';
import { CollapsibleNav } from '../components/CollapsibleNav';
import { savePeriod, savedPeriod } from '../period';
import { formatMoney } from '../format';
import { AppHeader } from '../components/AppHeader';
import { BarChart, type Bar } from '../components/BarChart';
import { DonutChart, type Slice } from '../components/DonutChart';
import { Banner, EmptyState, Icon, Spinner } from '../components/ui';
import { useSettings } from '../state/settings';
import type { SalesFigures, SalesReport, Settings, ShiftRow, ZRow } from '../types';

type Value = string | number | null;
type Row = Record<string, Value>;

interface Column {
  label: string;
  key: string;
  /** 'reprint' is a button that opens the invoice of the row's order number for printing (marked REPRINT). */
  kind?: 'money' | 'when' | 'date' | 'reprint';
}

/** What a report asks for: a period of days (with a discount type, for a discount book), a stock threshold, or days to look back. */
type Input = 'period' | 'book' | 'journal' | 'threshold' | 'lookback' | 'none';

interface Report {
  key: string;
  label: string;
  icon: string;
  input: Input;
  /** Under api/reports; absent for the reports with their own layout. */
  path?: string;
  columns?: Column[];
  /** BIR books list the latest first (RMO 24-2023 checklist); the server sends oldest first. */
  newestFirst?: boolean;
  /** Statutory discount columns that are always shown (SC, PWD ...), instead of only those that occurred in the period. */
  fixedCodes?: string[];
  /** The book's columns depend on which book (SC, PWD ...) is chosen. */
  columnsFor?: (code: string) => Column[];
  /** A bar chart of one column over the rows, drawn above the table (columns for an ordered axis like hours). */
  chart?: { title: string; label: string; value: string; columns?: boolean; top?: number; count?: boolean };
  /** A ring of each group's share of one column; `group` sums rows that share a value (products by category). */
  donut?: { title: string; group: string; value?: string; count?: boolean };
}

const people: Column[] = [
  { label: 'Receipts', key: 'receipts' },
  { label: 'Gross', key: 'gross', kind: 'money' },
  { label: 'Discounts', key: 'discount', kind: 'money' },
  { label: 'Sales', key: 'sales', kind: 'money' },
  { label: 'Returns', key: 'returns', kind: 'money' },
  { label: 'Net sales', key: 'netSales', kind: 'money' },
  { label: 'Average sale', key: 'averageSale', kind: 'money' },
];
const slots: Column[] = [
  { label: 'Receipts', key: 'receipts' },
  { label: 'Sales', key: 'sales', kind: 'money' },
  { label: 'Average sale', key: 'averageSale', kind: 'money' },
];

const SALES: Report[] = [
  { key: 'sales', label: 'Sales summary', icon: 'monitoring', input: 'period' },
  {
    key: 'associates', label: 'By associate', icon: 'badge', input: 'period', path: 'associates',
    columns: [{ label: 'Sold by', key: 'name' }, { label: 'Units', key: 'units' }, ...people],
    chart: { title: 'Sales by associate', label: 'name', value: 'sales' },
    donut: { title: 'Share of sales by associate', group: 'name', value: 'sales' },
  },
  {
    key: 'branches', label: 'By branch', icon: 'store', input: 'period', path: 'branches',
    columns: [{ label: 'Branch', key: 'branch' }, ...people],
    chart: { title: 'Sales by branch', label: 'branch', value: 'sales' },
    donut: { title: 'Share of sales by branch', group: 'branch', value: 'sales' },
  },
  {
    key: 'products', label: 'By product', icon: 'category', input: 'period', path: 'products',
    columns: [
      { label: 'SKU', key: 'sku' },
      { label: 'Product', key: 'name' },
      { label: 'Category', key: 'category' },
      { label: 'Units', key: 'units' },
      { label: 'Gross', key: 'gross', kind: 'money' },
      { label: 'Discounts', key: 'discount', kind: 'money' },
      { label: 'Sales', key: 'sales', kind: 'money' },
      { label: 'Net of tax', key: 'netOfTax', kind: 'money' },
      { label: 'Cost', key: 'cost', kind: 'money' },
      { label: 'Margin', key: 'margin', kind: 'money' },
      { label: 'Margin %', key: 'marginPercent' },
    ],
    chart: { title: 'Top 10 products by sales', label: 'name', value: 'sales', top: 10 },
    donut: { title: 'Sales by category', group: 'category', value: 'sales' },
  },
  {
    key: 'hours', label: 'By hour', icon: 'schedule', input: 'period', path: 'hours',
    columns: [{ label: 'Hour', key: 'slot' }, ...slots],
    chart: { title: 'Sales by hour of the day', label: 'slot', value: 'sales', columns: true },
  },
  {
    key: 'weekdays', label: 'By weekday', icon: 'date_range', input: 'period', path: 'weekdays',
    columns: [{ label: 'Day', key: 'slot' }, ...slots],
    chart: { title: 'Sales by day of the week', label: 'slot', value: 'sales', columns: true },
  },
  {
    key: 'promotions', label: 'Promotions', icon: 'sell', input: 'period', path: 'promotions',
    columns: [
      { label: 'Promotion', key: 'name' },
      { label: 'Receipts', key: 'orders' },
      { label: 'Units', key: 'units' },
      { label: 'Given away', key: 'saving', kind: 'money' },
    ],
    chart: { title: 'Savings given by promotion', label: 'name', value: 'saving' },
    donut: { title: 'Share of savings by promotion', group: 'name', value: 'saving' },
  },
];

/** What each statutory book calls its holder and ID (RMO 24-2023 Annex E-2 to E-5). */
const BOOK_LABELS: Record<string, [string, string, string]> = {
  SC: ['Name', 'OSCA ID / SC ID', 'SC TIN'],
  PWD: ['Name of PWD', 'PWD ID no.', 'PWD TIN no.'],
  NAAC: ['Name of NAAC', 'PNSTM ID', 'TIN'],
  SP: ['Name of SP', 'SPIC no.', 'TIN'],
  MOV: ['MOV name', 'MOV ID no.', 'TIN'],
};

function bookColumns(code: string): Column[] {
  const [name, id, tin] = BOOK_LABELS[code] ?? ['Name', 'ID no.', 'TIN'];
  return [
    { label: 'Date', key: 'paidAt', kind: 'when' },
    { label: name, key: 'holderName' },
    { label: id, key: 'holderIdNumber' },
    { label: tin, key: 'holderTin' },
    { label: 'Invoice no.', key: 'invoice' },
    { label: 'Reset invoice no.', key: 'reset' },
    ...(code ? [] : [{ label: 'Category', key: 'category' } as Column]),
    { label: 'Total sales (VAT inc)', key: 'totalSale', kind: 'money' },
    { label: 'VAT amount', key: 'vatAmount', kind: 'money' },
    { label: 'VAT-exempt sales', key: 'vatExemptSales', kind: 'money' },
    { label: 'VATable sales', key: 'vatable', kind: 'money' },
    { label: 'Discount', key: 'discount', kind: 'money' },
    { label: 'Net sales', key: 'netSales', kind: 'money' },
    { label: '', key: 'order', kind: 'reprint' },
  ];
}

/** The books and reports RMO 24-2023 asks a POS to produce on demand. */
const BIR: Report[] = [
  {
    key: 'invoices', label: 'Sales invoices', icon: 'description', input: 'period', path: 'invoices', newestFirst: true,
    donut: { title: 'Sales by payment method', group: 'tenders', value: 'total' },
    columns: [
      { label: 'Invoice no.', key: 'invoice' },
      { label: 'Paid', key: 'paidAt', kind: 'when' },
      { label: 'Cashier', key: 'cashier' },
      { label: 'Terminal', key: 'terminal' },
      { label: 'Sold to', key: 'soldTo' },
      { label: 'TIN', key: 'tin' },
      { label: 'Gross', key: 'gross', kind: 'money' },
      { label: 'Discount', key: 'discount', kind: 'money' },
      { label: 'Taxable', key: 'vatable', kind: 'money' },
      { label: 'Tax', key: 'tax', kind: 'money' },
      { label: 'Exempt', key: 'exempt', kind: 'money' },
      { label: 'Total', key: 'total', kind: 'money' },
      { label: 'Paid by', key: 'tenders' },
      { label: 'Status', key: 'status' },
      { label: 'Prints', key: 'prints' },
      { label: '', key: 'order', kind: 'reprint' },
    ],
  },
  {
    key: 'bir', label: 'BIR sales summary', icon: 'account_balance', input: 'period', path: 'bir', newestFirst: true,
    chart: { title: 'Gross sales per day', label: 'businessDate', value: 'gross', columns: true },
    fixedCodes: ['SC', 'PWD', 'NAAC', 'MOV', 'SP'],
    columns: [
      { label: 'Date', key: 'businessDate', kind: 'date' },
      { label: 'Beg. invoice no.', key: 'beginReceipt' },
      { label: 'End invoice no.', key: 'endReceipt' },
      { label: 'Grand accum. sales ending', key: 'presentAccumulated', kind: 'money' },
      { label: 'Grand accum. sales beginning', key: 'previousAccumulated', kind: 'money' },
      { label: 'Reset counter no.', key: 'resetCounter' },
      { label: 'Manual invoice beg.', key: 'manualInvoiceFrom' },
      { label: 'Manual invoice end', key: 'manualInvoiceTo' },
      { label: 'Gross sales for the day', key: 'gross', kind: 'money' },
      { label: 'VATable sales', key: 'vatable', kind: 'money' },
      { label: 'VAT amount', key: 'tax', kind: 'money' },
      { label: 'VAT-exempt sales', key: 'exempt', kind: 'money' },
      { label: 'Zero-rated sales', key: 'zeroRated', kind: 'money' },
      { label: 'Discount', key: 'discount', kind: 'money' },
      { label: 'Total discounts', key: 'totalDiscounts', kind: 'money' },
      { label: 'Void', key: 'voids', kind: 'money' },
      { label: 'Cancel', key: 'cancels', kind: 'money' },
      { label: 'Returns', key: 'returns', kind: 'money' },
      { label: 'VAT adjustment SC', key: 'vatadj:SC', kind: 'money' },
      { label: 'VAT adjustment PWD', key: 'vatadj:PWD', kind: 'money' },
      { label: 'Total VAT adjustment', key: 'vatAdjustment', kind: 'money' },
      { label: 'VAT payable', key: 'vatPayable', kind: 'money' },
      { label: 'Net sales', key: 'netSales', kind: 'money' },
      { label: 'Total income', key: 'totalIncome', kind: 'money' },
      { label: 'Z counter', key: 'zCounter' },
      { label: 'Remarks', key: 'remarks' },
      { label: '', key: 'order', kind: 'reprint' },
    ],
  },
  {
    key: 'daily', label: 'Daily sales summary', icon: 'event_note', input: 'period', path: 'daily', newestFirst: true,
    chart: { title: 'Total sales per day', label: 'date', value: 'totalSales', columns: true },
    columns: [
      { label: 'Date', key: 'date' },
      { label: 'Invoice no.', key: 'invoice' },
      { label: 'Total sales', key: 'totalSales', kind: 'money' },
      { label: 'Discount', key: 'discount', kind: 'money' },
      { label: 'VAT amount', key: 'vatAmount', kind: 'money' },
      { label: 'VATable sales', key: 'vatable', kind: 'money' },
      { label: 'Net value', key: 'netValue', kind: 'money' },
      { label: 'Invoice reset no.', key: 'reset' },
      { label: '', key: 'order', kind: 'reprint' },
    ],
  },
  { key: 'readings', label: 'X and Z readings', icon: 'receipt', input: 'period' },
  {
    key: 'journal', label: 'Electronic journal', icon: 'receipt_long', input: 'journal', path: 'journal', newestFirst: true,
    columns: [
      { label: 'ID', key: 'id' },
      { label: 'Transaction', key: 'transaction' },
      { label: 'Report date', key: 'reportDate' },
      { label: 'Report time', key: 'reportTime' },
      { label: 'Start date', key: 'startDate', kind: 'when' },
      { label: 'End date', key: 'endDate', kind: 'when' },
      { label: 'Cashier', key: 'cashier' },
      { label: 'Terminal', key: 'terminal' },
      { label: 'Invoice no.', key: 'invoice' },
      { label: 'Beg. invoice no.', key: 'begInvoice' },
      { label: 'End invoice no.', key: 'endInvoice' },
      { label: 'Invoice reset no.', key: 'invoiceReset' },
      { label: 'Void no.', key: 'voidNo' },
      { label: 'Beg. void no.', key: 'begVoid' },
      { label: 'End void no.', key: 'endVoid' },
      { label: 'Void reset no.', key: 'voidReset' },
      { label: 'Cancel no.', key: 'cancelNo' },
      { label: 'Beg. cancel no.', key: 'begCancel' },
      { label: 'End cancel no.', key: 'endCancel' },
      { label: 'Cancel reset no.', key: 'cancelReset' },
      { label: 'Z counter no.', key: 'zCounter' },
      { label: 'Z counter reset no.', key: 'zReset' },
      { label: 'Res. accum. sales', key: 'resAccum', kind: 'money' },
      { label: 'Prev. accum. sales', key: 'prevAccum', kind: 'money' },
      { label: 'Sales for the day', key: 'salesForTheDay', kind: 'money' },
      { label: 'VATable sales', key: 'vatable', kind: 'money' },
      { label: 'VAT amount', key: 'vat', kind: 'money' },
      { label: 'VAT-exempt sales', key: 'exempt', kind: 'money' },
      { label: 'Zero-rated sales', key: 'zeroRated', kind: 'money' },
      { label: 'Gross amount', key: 'gross', kind: 'money' },
      { label: 'Less discount', key: 'lessDiscount', kind: 'money' },
      { label: 'Less VAT adjustment', key: 'lessVatAdjustment', kind: 'money' },
      { label: 'Net of VAT amount', key: 'netOfVat', kind: 'money' },
      { label: 'Net amount', key: 'net', kind: 'money' },
      { label: 'Voided amount', key: 'voided', kind: 'money' },
      { label: 'Cancelled amount', key: 'cancelled', kind: 'money' },
      { label: 'SC discount', key: 'sc', kind: 'money' },
      { label: 'PWD discount', key: 'pwd', kind: 'money' },
      { label: 'NAAC discount', key: 'naac', kind: 'money' },
      { label: 'MOV discount', key: 'mov', kind: 'money' },
      { label: 'SP discount', key: 'sp', kind: 'money' },
      { label: 'Receipt status', key: 'status' },
      { label: 'Opening fund', key: 'openingFund', kind: 'money' },
      { label: 'Cash in drawer', key: 'cashInDrawer', kind: 'money' },
      { label: 'Cash payment', key: 'cashPayment', kind: 'money' },
      { label: 'E-wallet payment', key: 'eWalletPayment', kind: 'money' },
      { label: 'Credit card payment', key: 'creditCardPayment', kind: 'money' },
      { label: 'Less withdrawal', key: 'lessWithdrawal', kind: 'money' },
      { label: 'Total payments', key: 'totalPayments', kind: 'money' },
      { label: 'Short / over', key: 'shortOver', kind: 'money' },
      { label: '', key: 'order', kind: 'reprint' },
    ],
  },
  {
    key: 'detailed', label: 'Detailed sales', icon: 'list_alt', input: 'period', path: 'detailed',
    columns: [
      { label: 'Receipt', key: 'receipt' },
      { label: 'Paid', key: 'paidAt', kind: 'when' },
      { label: 'SKU', key: 'sku' },
      { label: 'Product', key: 'name' },
      { label: 'Variant', key: 'variant' },
      { label: 'Qty', key: 'quantity' },
      { label: 'Unit price', key: 'unitPrice', kind: 'money' },
      { label: 'Gross', key: 'gross', kind: 'money' },
      { label: 'Discount', key: 'discount', kind: 'money' },
      { label: 'Net', key: 'net', kind: 'money' },
      { label: 'Tax', key: 'tax', kind: 'money' },
    ],
  },
  {
    key: 'cash', label: 'Cash accountability', icon: 'payments', input: 'period', path: 'cash',
    columns: [
      { label: 'Opened', key: 'openedAt', kind: 'when' },
      { label: 'Closed', key: 'closedAt', kind: 'when' },
      { label: 'Terminal', key: 'terminal' },
      { label: 'Cashier', key: 'cashier' },
      { label: 'Opening fund', key: 'openingCash', kind: 'money' },
      { label: 'Cash sales', key: 'cashSales', kind: 'money' },
      { label: 'Non-cash', key: 'nonCashSales', kind: 'money' },
      { label: 'Cash in', key: 'cashIn', kind: 'money' },
      { label: 'Cash out', key: 'cashOut', kind: 'money' },
      { label: 'Refunds', key: 'cashRefunds', kind: 'money' },
      { label: 'Expected', key: 'expectedCash', kind: 'money' },
      { label: 'Counted', key: 'countedCash', kind: 'money' },
      { label: 'Short / over', key: 'shortOver', kind: 'money' },
    ],
  },
  {
    key: 'discounts', label: 'Discount books', icon: 'elderly', input: 'book', path: 'discounts', newestFirst: true,
    columns: bookColumns(''), columnsFor: bookColumns,
  },
  {
    key: 'voids', label: 'Voids', icon: 'block', input: 'period', path: 'voids', newestFirst: true,
    donut: { title: 'Voided amount by reason', group: 'reason', value: 'total' },
    columns: [
      { label: 'Date', key: 'voidedAt', kind: 'when' },
      { label: 'Void no.', key: 'voidNo' },
      { label: 'Reset no.', key: 'voidReset' },
      { label: 'Invoice no.', key: 'invoice' },
      { label: 'Transaction', key: 'order' },
      { label: 'Reason', key: 'reason' },
      { label: 'Approved by', key: 'approvedBy' },
      { label: 'Sent', key: 'sentAt', kind: 'when' },
      { label: 'Sold by', key: 'soldBy' },
      { label: 'Invoice customer', key: 'customer' },
      { label: 'Items', key: 'items' },
      { label: 'Amount', key: 'total', kind: 'money' },
      { label: 'Refunded', key: 'refunded', kind: 'money' },
      { label: 'Refunded as', key: 'refundedAs' },
      { label: '', key: 'slip', kind: 'reprint' },
    ],
  },
  {
    key: 'cancels', label: 'Cancels', icon: 'cancel', input: 'period', path: 'cancels', newestFirst: true,
    donut: { title: 'Cancelled amount by person', group: 'by', value: 'total' },
    columns: [
      { label: 'Date', key: 'cancelledAt', kind: 'when' },
      { label: 'Cancel no.', key: 'cancelNo' },
      { label: 'Reset no.', key: 'cancelReset' },
      { label: 'Transaction', key: 'order' },
      { label: 'Cancelled by', key: 'by' },
      { label: 'Invoice customer', key: 'customer' },
      { label: 'Items', key: 'items' },
      { label: 'Amount', key: 'total', kind: 'money' },
    ],
  },
  {
    key: 'returns', label: 'Returns', icon: 'assignment_return', input: 'period', path: 'returns', newestFirst: true,
    donut: { title: 'Refunds by resolution', group: 'resolution', value: 'refund' },
    columns: [
      { label: 'Return', key: 'number' },
      { label: 'Receipt', key: 'receipt' },
      { label: 'Approved', key: 'approvedAt', kind: 'when' },
      { label: 'Raised by', key: 'raisedBy' },
      { label: 'Approved by', key: 'approvedBy' },
      { label: 'Resolution', key: 'resolution' },
      { label: 'Refund', key: 'refund', kind: 'money' },
    ],
  },
];

const STOCK: Report[] = [
  {
    key: 'low-stock', label: 'Low stock', icon: 'production_quantity_limits', input: 'threshold', path: 'stock/low',
    donut: { title: 'Low-stock items by category', group: 'category', count: true },
    columns: [
      { label: 'SKU', key: 'sku' },
      { label: 'Product', key: 'name' },
      { label: 'Variant', key: 'variant' },
      { label: 'Category', key: 'category' },
      { label: 'Aisle', key: 'aisle' },
      { label: 'On hand', key: 'quantity' },
    ],
  },
  {
    key: 'over-stock', label: 'Over maximum', icon: 'inventory', input: 'none', path: 'stock/over',
    donut: { title: 'Over-stock items by category', group: 'category', count: true },
    columns: [
      { label: 'SKU', key: 'sku' },
      { label: 'Product', key: 'name' },
      { label: 'Variant', key: 'variant' },
      { label: 'Category', key: 'category' },
      { label: 'Aisle', key: 'aisle' },
      { label: 'On hand', key: 'quantity' },
      { label: 'Maximum', key: 'max' },
    ],
  },
  {
    key: 'slow-moving', label: 'Slow moving', icon: 'hourglass_bottom', input: 'lookback', path: 'stock/slow',
    chart: { title: 'Top 10 idle stock by cost', label: 'name', value: 'stockValue', top: 10 },
    donut: { title: 'Idle stock cost by category', group: 'category', value: 'stockValue' },
    columns: [
      { label: 'SKU', key: 'sku' },
      { label: 'Product', key: 'name' },
      { label: 'Category', key: 'category' },
      { label: 'On hand', key: 'onHand' },
      { label: 'Sold', key: 'sold' },
      { label: 'Last sold', key: 'lastSold', kind: 'date' },
      { label: 'Stock at cost', key: 'stockValue', kind: 'money' },
    ],
  },
  {
    key: 'transfers', label: 'Stock transfers', icon: 'swap_horiz', input: 'period', path: 'stock/transfers',
    donut: { title: 'Transfers by status', group: 'status', count: true },
    columns: [
      { label: 'Number', key: 'number' },
      { label: 'From', key: 'from' },
      { label: 'To', key: 'to' },
      { label: 'Status', key: 'status' },
      { label: 'Units sent', key: 'units' },
      { label: 'Units received', key: 'receivedUnits' },
      { label: 'Created', key: 'createdAt', kind: 'when' },
      { label: 'Sent', key: 'sentAt', kind: 'when' },
      { label: 'Received', key: 'receivedAt', kind: 'when' },
    ],
  },
  {
    key: 'movements', label: 'Stock movements', icon: 'swap_vert', input: 'period', path: 'stock/movements',
    donut: { title: 'Movements by kind', group: 'kind', count: true },
    columns: [
      { label: 'When', key: 'at', kind: 'when' },
      { label: 'Kind', key: 'kind' },
      { label: 'SKU', key: 'sku' },
      { label: 'Product', key: 'name' },
      { label: 'Variant', key: 'variant' },
      { label: 'Change', key: 'change' },
      { label: 'Before', key: 'before' },
      { label: 'After', key: 'after' },
      { label: 'Reference', key: 'reference' },
      { label: 'By', key: 'by' },
    ],
  },
  {
    key: 'variance', label: 'Count variance', icon: 'difference', input: 'period', path: 'stock/variance',
    columns: [
      { label: 'When', key: 'at', kind: 'when' },
      { label: 'SKU', key: 'sku' },
      { label: 'Product', key: 'name' },
      { label: 'Variant', key: 'variant' },
      { label: 'System', key: 'before' },
      { label: 'Counted', key: 'after' },
      { label: 'Variance', key: 'variance' },
      { label: 'Value at cost', key: 'value', kind: 'money' },
      { label: 'Reason', key: 'reason' },
      { label: 'By', key: 'by' },
    ],
  },
];

const ALL = [...SALES, ...BIR, ...STOCK];

/** The business's local date, yyyy-mm-dd: the default period is today. */
function today(settings: Settings): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: settings.timeZone || undefined }).format(new Date());
}

function formatter(settings: Settings, withTime: boolean) {
  const format = new Intl.DateTimeFormat(settings.locale || undefined, {
    timeZone: settings.timeZone || undefined,
    dateStyle: 'medium',
    ...(withTime ? { timeStyle: 'short' as const } : {}),
  });
  return (iso: string) => format.format(new Date(iso));
}

function show(value: Value, kind: Column['kind'], settings: Settings): string {
  if (value == null || value === '') return '';
  if (kind === 'money') return formatMoney(Number(value));
  if (kind === 'when' || kind === 'date') return formatter(settings, kind === 'when')(String(value));
  return String(value);
}

/** Flattens a BIR row's figures beside its own fields, so one column list reads both. */
const flatten = (row: Row & { figures?: SalesFigures }): Row => {
  const { special = {}, specialVat = {}, ...figures } = (row.figures ?? {}) as Partial<SalesFigures> & { specialVat?: Record<string, number> };
  const byCode = Object.fromEntries(Object.entries(special).map(([code, value]) => [`special:${code}`, value]));
  const vatByCode = Object.fromEntries(Object.entries(specialVat).map(([code, value]) => [`vatadj:${code}`, value]));
  const computed = row.figures
    ? {
        totalDiscounts: (figures.discount ?? 0) + Object.values(special).reduce((a, b) => a + b, 0),
        vatPayable: figures.tax ?? 0,
        totalIncome: figures.netSales ?? 0,
      }
    : {};
  return { ...row, ...figures, ...computed, ...byCode, ...vatByCode, figures: null } as Row;
};

/** One sheet of rows: money stays numbers so a spreadsheet can add it up; the rest reads as it does on screen. */
function sheet(allColumns: Column[], rows: Row[], settings: Settings) {
  const columns = allColumns.filter((c) => c.kind !== 'reprint');
  return {
    headers: columns.map((c) => c.label),
    rows: rows.map((row) => columns.map((c) => (c.kind === 'money' ? (row[c.key] == null || row[c.key] === '' ? null : Number(row[c.key])) : show(row[c.key], c.kind, settings)))),
  };
}

function saveBlob(blob: Blob, fileName: string) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(blob);
  link.download = fileName;
  link.click();
  URL.revokeObjectURL(link.href);
}

/** The Excel workbook (.xlsx) of the rows on screen, made by the server. */
async function saveXlsx(name: string, allColumns: Column[], rows: Row[], settings: Settings) {
  saveBlob(await api.reportXlsx({ title: name, ...sheet(allColumns, rows, settings) }), `${name}.xlsx`);
}

function saveCsv(name: string, allColumns: Column[], rows: Row[], settings: Settings) {
  const columns = allColumns.filter((c) => c.kind !== 'reprint');
  const cell = (text: string) => (/[",\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text);
  const lines = [
    columns.map((c) => cell(c.label)).join(','),
    // Money stays a plain number so a spreadsheet can add it up.
    ...rows.map((row) => columns.map((c) => cell(c.kind === 'money' ? String(row[c.key] ?? '') : show(row[c.key], c.kind, settings))).join(',')),
  ];
  const link = document.createElement('a');
  link.href = URL.createObjectURL(new Blob([lines.join('\r\n')], { type: 'text/csv' }));
  link.download = `${name}.csv`;
  link.click();
  URL.revokeObjectURL(link.href);
}

/** /reports/:key: the list of reports on the left, the chosen one on the right, ready to print or save as CSV. */
export function Reports() {
  const { key = '' } = useParams();
  const { settings } = useSettings();
  const [search, setSearch] = useSearchParams();
  const report = ALL.find((r) => r.key === key);
  if (!report) return <Navigate to="/reports/sales" replace />;

  // The range chosen last stays across reports and pages (until the tab closes); the address can still carry its own.
  const saved = savedPeriod();
  const from = search.get('from') ?? saved?.from ?? today(settings);
  const to = search.get('to') ?? (search.get('from') ? from : (saved?.to ?? from));
  const threshold = search.get('threshold') ?? '';
  const days = search.get('days') ?? '90';
  const code = search.get('code') ?? '';
  const type = search.get('type') ?? '';
  const status = search.get('status') ?? '';
  const set = (name: string, value: string) => {
    const next = new URLSearchParams(search);
    next.set(name, value);
    if (name === 'from' || name === 'to') savePeriod(name === 'from' ? value : from, name === 'to' ? value : to);
    setSearch(next, { replace: true });
  };
  const params: Record<string, string> =
    report.input === 'period' ? { from, to } : report.input === 'journal' ? { from, to, ...(type ? { type } : {}), ...(status ? { status } : {}) } : report.input === 'book' ? { from, to, code } : report.input === 'threshold' ? (threshold ? { threshold } : {}) : report.input === 'lookback' ? { days } : {};

  return (
    <div className="flex min-h-full flex-col bg-surface print:bg-white">
      <div className="print:hidden">
        <AppHeader />
      </div>
      <main className="mx-auto grid w-full max-w-[1280px] flex-1 grid-cols-1 items-start gap-4 px-6 py-5 print:block print:p-0 lg:grid-cols-[230px_minmax(0,1fr)] lg:gap-6">
        <CollapsibleNav label={report.label} ariaLabel="Reports" className="flex-col gap-2 rounded-2xl bg-white p-4 shadow-tile print:hidden lg:sticky lg:top-[92px]">
          <NavGroup title="Sales" reports={SALES} />
          <NavGroup title="BIR" reports={BIR} />
          {settings.merchandiseEnabled && <NavGroup title="Shop inventory" reports={STOCK} />}
          <NavLink to="/reports/fuel-reconciliation" className="flex h-12 items-center gap-3 rounded-xl px-3 text-sm hover:bg-surface-container-low">
            <Icon name="local_gas_station" /><span>Fuel reconciliation</span>
          </NavLink>
          <NavLink to="/audit" className="mt-2 flex h-12 items-center gap-3 rounded-xl border-t border-outline-variant/30 px-3 text-[14px] text-on-surface-variant hover:bg-surface-container-low hover:text-on-surface">
            <Icon name="fact_check" className="flex-shrink-0 text-[22px]" />
            <span className="truncate">Audit trail</span>
          </NavLink>
        </CollapsibleNav>

        <section className="flex min-w-0 flex-col gap-4">
          <div className="flex flex-wrap items-end gap-3">
            <div className="mr-auto">
              <h1 className="font-serif text-[24px] text-on-surface">{report.label}</h1>
              <p className="hidden text-[12px] print:block">
                {settings.businessName} · {code && report.input === 'book' ? `${code} · ` : ''}{report.input === 'period' || report.input === 'book' || report.input === 'journal' ? (from === to ? from : `${from} to ${to}`) : report.input === 'threshold' ? (threshold ? `${threshold} or fewer on hand` : 'Below each item\'s minimum') : report.input === 'lookback' ? `Sales in the last ${days} days` : ''}
              </p>
            </div>
            <div className="flex flex-wrap items-end gap-3 print:hidden">
              {report.input === 'book' && <BookPicker code={code} onChange={(value) => set('code', value)} />}
              {report.input === 'journal' && (
                <>
                  <Labelled label="Transaction">
                    <select value={type} onChange={(e) => set('type', e.target.value)} className={inputClass}>
                      <option value="">All</option>
                      <option value="invoice">Invoice</option>
                      <option value="x">X-read</option>
                      <option value="z">Z-read</option>
                      <option value="void">Void</option>
                      <option value="cancel">Cancel</option>
                    </select>
                  </Labelled>
                  <Labelled label="Receipt status">
                    <select value={status} onChange={(e) => set('status', e.target.value)} className={inputClass}>
                      <option value="">All</option>
                      <option value="regular">Regular</option>
                      <option value="discounted">Discounted</option>
                      <option value="void">Void</option>
                      <option value="cancel">Cancel</option>
                    </select>
                  </Labelled>
                </>
              )}
              {(report.input === 'period' || report.input === 'book' || report.input === 'journal') && (
                <>
                  <Labelled label="From">
                    <input type="date" value={from} onChange={(e) => set('from', e.target.value)} className={inputClass} />
                  </Labelled>
                  <Labelled label="To">
                    <input type="date" value={to} min={from} onChange={(e) => set('to', e.target.value)} className={inputClass} />
                  </Labelled>
                </>
              )}
              {report.input === 'threshold' && (
                <Labelled label="On hand at most">
                  <input type="number" min={0} value={threshold} placeholder="Item minimum" onChange={(e) => set('threshold', e.target.value)} className={`${inputClass} w-36`} />
                </Labelled>
              )}
              {report.input === 'lookback' && (
                <Labelled label="Days of sales">
                  <input type="number" min={1} value={days} onChange={(e) => set('days', e.target.value)} className={`${inputClass} w-28`} />
                </Labelled>
              )}
              <button type="button" onClick={() => window.print()} className="flex h-11 items-center gap-2 rounded-xl bg-white px-4 text-[14px] font-medium text-on-surface shadow-sm">
                <Icon name="print" className="text-[18px]" />
                Print
              </button>
            </div>
          </div>

          {report.key === 'sales' ? (
            <SalesSummary from={from} to={to} />
          ) : report.key === 'readings' ? (
            <ReadingList from={from} to={to} />
          ) : (
            <TableReport key={report.key} report={report} params={params} />
          )}
        </section>
      </main>
    </div>
  );
}

const inputClass = 'h-11 field-control';

function Labelled({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label className="flex flex-col gap-1 text-[12px] font-medium text-outline">
      {label}
      {children}
    </label>
  );
}

/** Which statutory book to show: all of them, or one (SC, PWD ...) as the BIR keeps them. */
function BookPicker({ code, onChange }: { code: string; onChange: (code: string) => void }) {
  const types = useAsync(() => api.specialDiscounts(), 'special-discounts');
  return (
    <Labelled label="Book">
      <select value={code} onChange={(e) => onChange(e.target.value)} className={inputClass}>
        <option value="">All</option>
        {(types.data ?? []).map((t) => (
          <option key={t.code} value={t.code}>
            {t.code} · {t.name}
          </option>
        ))}
      </select>
    </Labelled>
  );
}

/** Rows grouped by one column into slices of a ring: summed values, or a count of rows. */
function donutSlices(rows: Row[], donut: NonNullable<Report['donut']>): Slice[] {
  const sums = new Map<string, number>();
  for (const row of rows) {
    const name = String(row[donut.group] ?? '').trim() || 'Not set';
    sums.set(name, (sums.get(name) ?? 0) + (donut.value ? Math.abs(Number(row[donut.value] ?? 0)) : 1));
  }
  return [...sums].map(([label, value]) => ({ label, value }));
}

const countFormat = (value: number) => Math.round(value).toLocaleString();

/** Named things are ranked biggest first; an ordered axis (hours, days) keeps its order. */
function chartBars(rows: Row[], chart: NonNullable<Report['chart']>, newestFirst = false): Bar[] {
  // An ordered axis reads oldest first even when the table lists the newest first.
  const ranked = chart.columns ? (newestFirst ? [...rows].reverse() : rows) : [...rows].sort((a, b) => Number(b[chart.value]) - Number(a[chart.value]));
  return ranked.slice(0, chart.top ?? ranked.length).map((row) => ({
    label: String(row[chart.label] ?? '').replace(/^\d{4}-(\d\d-\d\d).*$/, '$1'),
    value: Number(row[chart.value] ?? 0),
    note: row.receipts != null ? `${row.receipts} receipts` : undefined,
  }));
}

function NavGroup({ title, reports }: { title: string; reports: Report[] }) {
  const [search] = useSearchParams();
  const { can } = useAuth();
  return (
    <>
      <span className="px-3 pt-2 text-[12px] font-medium text-outline">{title}</span>
      {reports.filter((r) => r.key !== 'branches' || can('reports.allbranches')).map((r) => (
        <NavLink
          key={r.key}
          // The period carries over from report to report.
          to={{ pathname: `/reports/${r.key}`, search: search.toString() }}
          className={({ isActive }) =>
            `flex h-12 items-center gap-3 rounded-xl px-3 text-[14px] transition-colors ${
              isActive ? 'bg-brand-tint font-semibold text-brand' : 'text-on-surface-variant hover:bg-surface-container-low hover:text-on-surface'
            }`
          }
        >
          <Icon name={r.icon} className="flex-shrink-0 text-[22px]" />
          <span className="truncate">{r.label}</span>
        </NavLink>
      ))}
    </>
  );
}

function TableReport({ report, params }: { report: Report; params: Record<string, string> }) {
  const { settings } = useSettings();
  const result = useAsync(() => api.report<Row[]>(report.path!, params), `${report.key}:${JSON.stringify(params)}`, { keepPrevious: false });
  const [q, setQ] = useState('');
  const [error, setError] = useState<string | null>(null);
  const all = (result.data ?? []).map(flatten);
  const ordered = report.newestFirst ? [...all].reverse() : all;
  const needle = q.trim().toLowerCase();
  const rows = needle ? ordered.filter((row) => Object.values(row).some((v) => v != null && String(v).toLowerCase().includes(needle))) : ordered;
  // One column per statutory discount (SC, PWD ...), after the ordinary discount: those that occur in the period, or the fixed list.
  const codes = report.fixedCodes
    ? report.fixedCodes.map((code) => `special:${code}`)
    : [...new Set(all.flatMap((row) => Object.keys(row).filter((k) => k.startsWith('special:'))))].sort();
  const base = report.columnsFor ? report.columnsFor(params.code ?? '') : report.columns!;
  const columns = base.flatMap((c) =>
    c.key === 'discount' && codes.length > 0
      ? [c, ...codes.map((key): Column => ({ label: `${key.slice(8)} discount`, key, kind: 'money' }))]
      : [c],
  );
  const name = `${report.key}-${Object.values(params).join('_')}`;

  return (
    <>
      {(result.error || error) && <Banner icon="error">{result.error ?? error}</Banner>}
      {result.loading && <Spinner label="Running the report" />}
      {result.data && all.length === 0 && <EmptyState icon={report.icon} title="Nothing in this period" />}
      {rows.length > 0 && (report.chart || report.donut) && (
        <div className={`grid grid-cols-1 gap-4 print:grid-cols-2 ${report.chart && report.donut ? 'xl:grid-cols-2' : ''}`}>
          {report.chart && (
            <BarChart
              title={report.chart.title}
              columns={report.chart.columns}
              format={report.chart.count ? countFormat : formatMoney}
              bars={chartBars(rows, report.chart, report.newestFirst)}
            />
          )}
          {report.donut && (
            <DonutChart
              title={report.donut.title}
              format={report.donut.count || !report.donut.value ? countFormat : formatMoney}
              slices={donutSlices(rows, report.donut)}
            />
          )}
        </div>
      )}
      {all.length > 0 && (
        <>
          <input
            type="search"
            value={q}
            onChange={(e) => setQ(e.target.value)}
            placeholder="Search"
            aria-label="Search this report"
            className="h-11 w-full max-w-sm field-control print:hidden"
          />
          <Table
            columns={columns}
            rows={rows}
            onCsv={() => saveCsv(name, columns, rows, settings)}
            onXlsx={() => saveXlsx(name, columns, rows, settings).catch((caught: unknown) => setError(errorMessage(caught)))}
          />
        </>
      )}
    </>
  );
}

/** The slip a row reprints: a Z-reading, an X-reading (till), or the sales invoice of its order. */
function slipOf(row: Row, orderKey: string): string | null {
  if (row.zId != null) return `/z-reading/${row.zId}`;
  if (row.xShiftId != null) return `/reading/${row.xShiftId}`;
  return row[orderKey] ? `/invoice/${encodeURIComponent(String(row[orderKey]))}` : null;
}

function Table({ columns, rows, onCsv, onXlsx, title }: { columns: Column[]; rows: Row[]; onCsv?: () => void; onXlsx?: () => void; title?: string }) {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const numeric = (c: Column) => c.kind === 'money' || rows.some((r) => typeof r[c.key] === 'number');
  // A money column with a total at the foot; counts are not summed (a "Z no." total is meaningless).
  const totals = columns.some((c) => c.kind === 'money');

  return (
    <div className="panel p-5 sm:p-6 print:p-0 print:shadow-none">
      {(title || onCsv || onXlsx) && (
        <div className="flex items-center justify-between px-2 py-1">
          <h2 className="text-[14px] font-semibold text-on-surface">{title}</h2>
          <div className="flex items-center gap-1 print:hidden">
            {onXlsx && (
              <button type="button" onClick={onXlsx} className="flex h-10 items-center gap-2 rounded-xl px-3 text-[13px] font-medium text-brand hover:bg-brand-tint">
                <Icon name="download" className="text-[18px]" />
                Excel
              </button>
            )}
            {onCsv && (
              <button type="button" onClick={onCsv} className="flex h-10 items-center gap-2 rounded-xl px-3 text-[13px] font-medium text-brand hover:bg-brand-tint">
                <Icon name="download" className="text-[18px]" />
                CSV
              </button>
            )}
          </div>
        </div>
      )}
      <div className="overflow-x-auto">
        <table className="tnum w-full text-[14px] print:text-[10px]">
          <thead>
            <tr className="bg-surface-container-low text-left text-[13px] font-bold text-on-surface-variant">
              {columns.map((c) => (
                <th key={c.key} className={`whitespace-nowrap px-3 py-2.5 font-bold ${numeric(c) ? 'text-right' : ''}`}>{c.label}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map((row, i) => (
              <tr key={i} className="border-t border-outline-variant/30 hover:bg-surface-container-low/60">
                {columns.map((c) => (
                  <td key={c.key} className={`whitespace-nowrap px-3 py-2.5 text-on-surface ${numeric(c) ? 'text-right' : ''}`}>
                    {c.kind === 'reprint' ? (
                      slipOf(row, c.key) && (
                        <button
                          type="button"
                          onClick={() => navigate(slipOf(row, c.key)!)}
                          className="flex h-9 items-center gap-1 rounded-lg px-2 font-medium text-brand hover:bg-brand-tint print:hidden"
                        >
                          <Icon name="print" className="text-[16px]" />
                          Reprint
                        </button>
                      )
                    ) : (
                      show(row[c.key], c.kind, settings)
                    )}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
          {totals && rows.length > 1 && (
            <tfoot>
              <tr className="border-t-2 border-outline-variant/60 font-semibold">
                {columns.map((c, i) => (
                  <td key={c.key} className={`whitespace-nowrap px-2 py-2 ${numeric(c) ? 'text-right' : ''}`}>
                    {c.kind === 'money' ? formatMoney(rows.reduce((sum, r) => sum + Number(r[c.key] ?? 0), 0)) : i === 0 ? 'Total' : ''}
                  </td>
                ))}
              </tr>
            </tfoot>
          )}
        </table>
      </div>
    </div>
  );
}

/** The period's money as BIR-style lines; shared by the sales summary and the X/Z reading. */
export function figureLines(f: SalesFigures, taxLabel: string): [string, number, boolean?][] {
  const t = taxLabel || 'Tax';
  return [
    ['Gross sales', f.gross],
    ['Less discounts', -f.discount || 0],
    ...Object.entries(f.special).map(([code, value]): [string, number] => [`Less ${code} discount`, -value || 0]),
    ...(f.vatAdjustment ? [[`Less ${taxLabel || 'tax'} on exempt sales`, -f.vatAdjustment] as [string, number]] : []),
    ['Sales', f.sales, true],
    // What customers paid with the tax taken out; "Net sales" below is the BIR's: sales less returns, tax still in.
    [`Net of ${t}`, f.sales - f.tax],
    ['Less returns', -f.returns || 0],
    ['Net sales', f.netSales, true],
    [`${t}able sales (without ${t})`, f.vatable],
    [t, f.tax],
    [`${t}-exempt sales`, f.exempt],
    ['Zero-rated sales', f.zeroRated],
    [`Voids (${f.voidCount})`, f.voids],
  ];
}

const DAY_MS = 86_400_000;
const isoDay = (ms: number) => new Date(ms).toISOString().slice(0, 10);

/** The period of the same length that ends the day before `from`. */
function previousPeriod(from: string, to: string): { from: string; to: string } {
  const start = Date.parse(`${from}T00:00:00Z`);
  const days = Math.round((Date.parse(`${to}T00:00:00Z`) - start) / DAY_MS) + 1;
  return { from: isoDay(start - days * DAY_MS), to: isoDay(start - DAY_MS) };
}

/** This period against the one before it: a pair of bars and the change, for the four figures a manager checks first. */
function PeriodComparison({ now, before, range }: { now: SalesReport; before: SalesReport; range: { from: string; to: string } }) {
  const rows = [
    { label: 'Sales', now: now.figures.sales, before: before.figures.sales, money: true },
    { label: 'Net sales', now: now.figures.netSales, before: before.figures.netSales, money: true },
    { label: 'Discounts', now: now.figures.discount, before: before.figures.discount, money: true },
    { label: 'Receipts', now: now.figures.receipts, before: before.figures.receipts, money: false },
  ];
  return (
    <figure className="panel p-4 print:break-inside-avoid print:shadow-none" aria-label="Compared with the previous period">
      <figcaption className="mb-3 flex flex-wrap items-center justify-between gap-2 text-[14px] font-semibold text-on-surface">
        Compared with the previous period
        <span className="flex items-center gap-3 text-[12px] font-normal text-on-surface-variant">
          <span className="flex items-center gap-1"><span aria-hidden className="h-2.5 w-2.5 rounded-sm bg-brand" />This period</span>
          <span className="flex items-center gap-1"><span aria-hidden className="h-2.5 w-2.5 rounded-sm bg-outline-variant" />{range.from} to {range.to}</span>
        </span>
      </figcaption>
      <div className="space-y-4">
        {rows.map((row) => {
          const top = Math.max(row.now, row.before, 1);
          const change = row.before > 0 ? ((row.now - row.before) / row.before) * 100 : null;
          const fmt = row.money ? formatMoney : countFormat;
          return (
            <div key={row.label} className="grid grid-cols-[110px_minmax(0,1fr)_72px] items-center gap-3 text-[14px]">
              <span className="font-semibold text-on-surface">{row.label}</span>
              <div className="space-y-1">
                {[{ v: row.now, c: 'bg-brand' }, { v: row.before, c: 'bg-outline-variant' }].map(({ v, c }) => (
                  <div key={c} className="flex items-center gap-2">
                    <div className={`h-2.5 rounded-r-[4px] ${c}`} style={{ width: `${Math.max(0, (v / top) * 100)}%`, minWidth: v > 0 ? 2 : 0 }} />
                    <span className="tnum text-[12px] text-on-surface-variant">{fmt(v)}</span>
                  </div>
                ))}
              </div>
              <span className={`tnum text-right text-[13px] font-bold ${change == null ? 'text-outline' : change < 0 === (row.label === 'Discounts') ? 'text-brand' : 'text-error'}`}>
                {change == null ? 'no data' : `${change > 0 ? '+' : ''}${change.toFixed(0)}%`}
              </span>
            </div>
          );
        })}
      </div>
    </figure>
  );
}

function SalesSummary({ from, to }: { from: string; to: string }) {
  const { settings } = useSettings();
  const result = useAsync(() => api.report<SalesReport>('sales', { from, to }), `sales:${from}:${to}`, { keepPrevious: false });
  const range = previousPeriod(from, to);
  const earlier = useAsync(() => api.report<SalesReport>('sales', range), `sales:${range.from}:${range.to}`, { keepPrevious: false });
  const data = result.data;
  const csv = (name: string, columns: Column[], rows: Row[]) => () => saveCsv(`${name}-${from}_${to}`, columns, rows, settings);
  const dayColumns: Column[] = [
    { label: 'Date', key: 'date' },
    { label: 'Receipts', key: 'receipts' },
    { label: 'Gross', key: 'gross', kind: 'money' },
    { label: 'Discount', key: 'discount', kind: 'money' },
    { label: 'Sales', key: 'sales', kind: 'money' },
  ];
  const tenderColumns: Column[] = [
    { label: 'Tender', key: 'method' },
    { label: 'Payments', key: 'count' },
    { label: 'Amount', key: 'amount', kind: 'money' },
  ];
  const categoryColumns: Column[] = [
    { label: 'Category', key: 'category' },
    { label: 'Units', key: 'quantity' },
    { label: 'Before discounts', key: 'amount', kind: 'money' },
  ];
  const sellerColumns: Column[] = [
    { label: 'Sold by', key: 'name' },
    { label: 'Receipts', key: 'receipts' },
    { label: 'Sales', key: 'sales', kind: 'money' },
  ];

  return (
    <>
      {result.error && <Banner icon="error">{result.error}</Banner>}
      {result.loading && <Spinner label="Running the report" />}
      {data && (
        <>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-4 print:grid-cols-3">
            {figureLines(data.figures, settings.taxLabel).map(([label, value, strong]) => (
              <div key={label} className="panel p-4 print:border print:shadow-none">
                <div className="text-[13px] font-semibold text-on-surface-variant">{label}</div>
                <div className={`tnum mt-1 text-[22px] font-bold leading-7 ${strong ? 'font-semibold text-brand' : 'text-on-surface'}`}>{formatMoney(value)}</div>
              </div>
            ))}
          </div>
          {data.figures.receipts === 0 && data.tenders.length === 0 ? (
            <EmptyState icon="monitoring" title="No sales in this period" />
          ) : (
            <>
              <BarChart
                title="Sales by day"
                columns
                format={formatMoney}
                bars={data.days.map((d) => ({ label: d.date.slice(5), value: d.sales, note: `${d.receipts} receipts` }))}
              />
              {earlier.data && <PeriodComparison now={data} before={earlier.data} range={range} />}
              <div className="grid grid-cols-1 gap-4 xl:grid-cols-2 print:grid-cols-2">
                <DonutChart title="Sales by payment method" format={formatMoney} slices={data.tenders.map((t) => ({ label: t.method, value: t.amount }))} />
                <DonutChart title="Sales by category" format={formatMoney} slices={data.categories.map((c) => ({ label: c.category, value: c.amount }))} />
              </div>
              <BarChart title="Sales by seller" format={formatMoney} bars={data.sellers.map((r) => ({ label: r.name, value: r.sales, note: `${r.receipts} receipts` })).sort((a, b) => b.value - a.value)} />
              <Table title={`By day · ${data.figures.receipts} receipts`} columns={dayColumns} rows={data.days} onCsv={csv('sales-by-day', dayColumns, data.days)} />
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 print:grid-cols-2">
                <Table title="By tender" columns={tenderColumns} rows={data.tenders as unknown as Row[]} onCsv={csv('sales-by-tender', tenderColumns, data.tenders as unknown as Row[])} />
                <Table title="By seller" columns={sellerColumns} rows={data.sellers} onCsv={csv('sales-by-seller', sellerColumns, data.sellers)} />
              </div>
              <Table title="By category" columns={categoryColumns} rows={data.categories} onCsv={csv('sales-by-category', categoryColumns, data.categories)} />
            </>
          )}
        </>
      )}
    </>
  );
}

function ReadingList({ from, to }: { from: string; to: string }) {
  const { settings } = useSettings();
  const navigate = useNavigate();
  const shifts = useAsync(() => api.report<ShiftRow[]>('readings', { from, to }), `readings:${from}:${to}`, { keepPrevious: false });
  const days = useAsync(() => api.report<ZRow[]>('zreadings', { from, to }), `zreadings:${from}:${to}`, { keepPrevious: false });
  const when = formatter(settings, true);
  const date = formatter(settings, false);
  const empty = shifts.data?.length === 0 && days.data?.length === 0;

  return (
    <>
      {(shifts.error || days.error) && <Banner icon="error">{shifts.error ?? days.error}</Banner>}
      {(shifts.loading || days.loading) && <Spinner label="Loading the readings" />}
      {empty && <EmptyState icon="receipt" title="No readings in this period" />}
      {days.data && days.data.length > 0 && (
        <div className="flex flex-col gap-1 rounded-2xl bg-white p-2 shadow-tile">
          {days.data.map((z) => (
            <button
              key={z.id}
              type="button"
              onClick={() => navigate(`/z-reading/${z.id}`)}
              className="flex h-14 items-center gap-4 rounded-xl px-3 text-left text-[14px] hover:bg-surface-container-low"
            >
              <span className="w-24 flex-shrink-0 font-semibold text-on-surface">Z-reading {z.zCounter}</span>
              <span className="w-48 flex-shrink-0 truncate text-on-surface">{z.closedBy}</span>
              <span className="tnum flex-1 truncate text-on-surface-variant">
                {date(z.businessDate)} • closed {when(z.closedAt)}
              </span>
              <Icon name="chevron_right" className="text-[20px] text-outline" />
            </button>
          ))}
        </div>
      )}
      {shifts.data && shifts.data.length > 0 && (
        <div className="flex flex-col gap-1 rounded-2xl bg-white p-2 shadow-tile">
          {shifts.data.map((shift) => (
            <button
              key={shift.id}
              type="button"
              onClick={() => navigate(`/reading/${shift.id}`)}
              className="flex h-14 items-center gap-4 rounded-xl px-3 text-left text-[14px] hover:bg-surface-container-low"
            >
              <span className={`w-24 flex-shrink-0 font-semibold ${shift.status === 'Open' ? 'text-brand' : 'text-on-surface'}`}>X-reading</span>
              <span className="w-48 flex-shrink-0 truncate text-on-surface">{shift.cashier}</span>
              <span className="tnum flex-1 truncate text-on-surface-variant">
                {when(shift.openedAt)} – {shift.closedAt ? when(shift.closedAt) : 'still open'}
              </span>
              <Icon name="chevron_right" className="text-[20px] text-outline" />
            </button>
          ))}
        </div>
      )}
    </>
  );
}
