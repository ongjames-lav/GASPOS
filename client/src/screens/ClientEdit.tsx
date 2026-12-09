import { useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { api, errorMessage } from '../api';
import { useAsync } from '../hooks';
import { normaliseMobile } from '../format';
import { Card, Field, fieldClass, FormPage } from '../components/FormPage';
import { Banner, Spinner } from '../components/ui';
import type { CustomerDetail } from '../types';

export function ClientEdit() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const loaded = useAsync(() => id ? api.customer(Number(id)) : Promise.resolve(null), `invoice-customer:${id ?? 'new'}`);
  const back = id ? `/customers?id=${id}` : '/customers';
  if (loaded.loading || loaded.error) return (
    <FormPage title={id ? 'Edit invoice customer' : 'Add invoice customer'} back={back} backLabel="invoice customers">
      {loaded.error ? <Banner icon="error">{loaded.error}</Banner> : <Spinner label="Loading invoice customer" />}
    </FormPage>
  );
  return <InvoiceCustomerForm key={id ?? 'new'} initial={loaded.data} defaultMobile={normaliseMobile(params.get('mobile') ?? '') ?? ''} />;
}

function InvoiceCustomerForm({ initial, defaultMobile }: { initial: CustomerDetail | null; defaultMobile: string }) {
  const navigate = useNavigate();
  const customer = initial?.summary;
  const [draft, setDraft] = useState({
    name: customer?.name ?? '', company: customer?.company ?? '',
    mobile: customer?.mobile ?? defaultMobile, email: customer?.email ?? '',
    tin: initial?.tin ?? '', address: initial?.address ?? '',
  });
  const [consent, setConsent] = useState(Boolean(customer?.consentAt));
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const save = async () => {
    if (!draft.name.trim()) return;
    setSaving(true);
    setError('');
    try {
      const payload = { ...draft, groupId: customer?.groupId ?? 0, notes: initial?.notes,
        tradeDiscountPercent: customer ? undefined : 0, consent };
      const saved = customer ? await api.updateCustomer(customer.id, payload) : await api.createCustomer(payload);
      navigate(`/customers?id=${saved.id}`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setSaving(false);
    }
  };

  const field = (key: keyof typeof draft, label: string, options?: { required?: boolean; type?: string; autoComplete?: string }) => (
    <Field label={label}>
      <input className={fieldClass} {...options} value={draft[key]}
        onChange={(event) => setDraft({ ...draft, [key]: event.target.value })} />
    </Field>
  );

  return <FormPage title={customer ? 'Edit invoice customer' : 'Add invoice customer'}
    back={customer ? `/customers?id=${customer.id}` : '/customers'} backLabel="invoice customers"
    actions={<button form="invoice-customer" type="submit" disabled={saving || !draft.name.trim()}
      className="h-12 rounded-xl bg-brand px-4 font-semibold text-white disabled:opacity-50">Save customer</button>}>
    {error && <Banner icon="error">{error}</Banner>}
    <Card>
      <form id="invoice-customer" className="grid gap-4" onSubmit={(event) => { event.preventDefault(); void save(); }}>
        {field('name', 'Customer or registered name', { required: true, autoComplete: 'name' })}
        <div className="grid gap-4 sm:grid-cols-2">
          {field('company', 'Company', { autoComplete: 'organization' })}
          {field('tin', 'Tax identification number (TIN)')}
          {field('mobile', 'Mobile', { type: 'tel', autoComplete: 'tel' })}
          {field('email', 'Email', { type: 'email', autoComplete: 'email' })}
        </div>
        {field('address', 'Billing address', { autoComplete: 'street-address' })}
        <label className="flex items-center gap-3 text-sm">
          <input type="checkbox" checked={consent} disabled={Boolean(customer?.consentAt)}
            onChange={(event) => setConsent(event.target.checked)} className="size-5 accent-brand" />
          Customer consents to saving their invoice details.
        </label>
      </form>
    </Card>
  </FormPage>;
}
